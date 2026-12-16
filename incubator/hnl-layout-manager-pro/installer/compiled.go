package main

import (
	"bytes"
	"crypto/sha256"
	"debug/pe"
	"encoding/hex"
	"encoding/json"
	"fmt"
	"io/fs"
	"strings"
)

type CompiledEntry struct {
	Year      int    `json:"year"`
	Framework string `json:"framework"`
	SHA256    string `json:"sha256"`
}
type CompiledIndex struct {
	Version string          `json:"version"`
	Entries []CompiledEntry `json:"entries"`
}

func targetKey(year int, tfm string) string { return fmt.Sprintf("%d/%s", year, tfm) }
func compiledPath(year int, tfm string) string {
	return "payload/compiled/" + targetKey(year, tfm) + "/HnlLayout.dll"
}

// Check CLR header in addition to PE architecture; not a signature or runtime certification.
func managedAMD64(b []byte) error {
	p, e := pe.NewFile(bytes.NewReader(b))
	if e != nil {
		return e
	}
	defer p.Close()
	h, ok := p.OptionalHeader.(*pe.OptionalHeader64)
	if p.Machine != pe.IMAGE_FILE_MACHINE_AMD64 || !ok || p.Characteristics&pe.IMAGE_FILE_DLL == 0 || h.NumberOfRvaAndSizes < 15 || h.DataDirectory[14].VirtualAddress == 0 || h.DataDirectory[14].Size < 72 {
		return fmt.Errorf("not a managed x64 DLL")
	}
	return nil
}
func expectedTargets(ts []Target) map[string]bool {
	m := map[string]bool{}
	for _, t := range ts {
		m[targetKey(t.Year, t.Framework)] = true
		if t.Updated != "" {
			m[targetKey(t.Year, t.Updated)] = true
		}
	}
	return m
}
func compiledIndex(data []byte, ts []Target, requireFull bool) (map[string]CompiledEntry, error) {
	var ix CompiledIndex
	if e := json.Unmarshal(data, &ix); e != nil {
		return nil, e
	}
	if ix.Version != "2.2.0" || len(ix.Entries) == 0 {
		return nil, fmt.Errorf("missing or wrong plugin version")
	}
	expected := expectedTargets(ts)
	m := map[string]CompiledEntry{}
	for _, x := range ix.Entries {
		k := targetKey(x.Year, x.Framework)
		h, e := hex.DecodeString(x.SHA256)
		if !expected[k] || e != nil || len(h) != 32 {
			return nil, fmt.Errorf("invalid compiled entry: %s", k)
		}
		if _, ok := m[k]; ok {
			return nil, fmt.Errorf("duplicate entry: %s", k)
		}
		m[k] = x
	}
	if requireFull && len(m) != len(expected) {
		return nil, fmt.Errorf("FULL requires %d variants; found %d", len(expected), len(m))
	}
	return m, nil
}
func checkedDLL(fsys fs.FS, entry CompiledEntry) ([]byte, error) {
	b, e := fs.ReadFile(fsys, compiledPath(entry.Year, entry.Framework))
	if e != nil {
		return nil, e
	}
	if !strings.EqualFold(fmt.Sprintf("%x", sha256.Sum256(b)), entry.SHA256) {
		return nil, fmt.Errorf("DLL checksum mismatch")
	}
	if e = managedAMD64(b); e != nil {
		return nil, e
	}
	return b, nil
}
