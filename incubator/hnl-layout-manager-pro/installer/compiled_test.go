package main

import (
	"crypto/sha256"
	"encoding/json"
	"fmt"
	"strings"
	"testing"
	"testing/fstest"
)

func testIndex(t *testing.T, ts []Target, entries []CompiledEntry, full bool, wantErr bool) {
	t.Helper()
	b, _ := json.Marshal(CompiledIndex{Version: "2.2.0", Entries: entries})
	_, err := compiledIndex(b, ts, full)
	if (err != nil) != wantErr {
		t.Fatalf("entries=%v full=%v err=%v", entries, full, err)
	}
}
func TestCompiledIndex(t *testing.T) {
	ts := []Target{{2023, "R24.2", "net48", ""}, {2025, "R25.0", "net8.0-windows", "net10.0-windows"}}
	e := CompiledEntry{2023, "net48", strings.Repeat("a", 64)}
	f := CompiledEntry{2025, "net8.0-windows", strings.Repeat("b", 64)}
	g := CompiledEntry{2025, "net10.0-windows", strings.Repeat("c", 64)}
	cases := []struct {
		name       string
		entries    []CompiledEntry
		full, fail bool
	}{
		{"partial", []CompiledEntry{e}, false, false}, {"full", []CompiledEntry{e, f, g}, true, false}, {"incomplete full", []CompiledEntry{e, f}, true, true}, {"duplicate", []CompiledEntry{e, e}, false, true}, {"empty", nil, false, true}, {"unknown year", []CompiledEntry{{2024, "net48", e.SHA256}}, false, true}, {"wrong tfm", []CompiledEntry{{2023, "net10.0-windows", e.SHA256}}, false, true}, {"bad digest", []CompiledEntry{{2023, "net48", "x"}}, false, true}}
	for _, c := range cases {
		t.Run(c.name, func(t *testing.T) { testIndex(t, ts, c.entries, c.full, c.fail) })
	}
}
func TestCheckedDLLReject(t *testing.T) {
	b := []byte("not a DLL")
	e := CompiledEntry{2023, "net48", fmt.Sprintf("%x", sha256.Sum256(b))}
	p := compiledPath(e.Year, e.Framework)
	t.Run("missing", func(t *testing.T) {
		if _, err := checkedDLL(fstest.MapFS{}, e); err == nil {
			t.Fatal("accepted missing DLL")
		}
	})
	t.Run("checksum", func(t *testing.T) {
		if _, err := checkedDLL(fstest.MapFS{p: &fstest.MapFile{Data: []byte("bad")}}, e); err == nil || !strings.Contains(err.Error(), "checksum") {
			t.Fatal(err)
		}
	})
	t.Run("not managed", func(t *testing.T) {
		if _, err := checkedDLL(fstest.MapFS{p: &fstest.MapFile{Data: b}}, e); err == nil {
			t.Fatal("accepted non DLL")
		}
	})
}
