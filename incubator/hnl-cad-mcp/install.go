package main

import (
	"bytes"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"runtime"
	"strings"
	"time"
)

func put(path string, b []byte) error {
	if err := os.MkdirAll(filepath.Dir(path), 0700); err != nil {
		return err
	}
	f, err := os.CreateTemp(filepath.Dir(path), ".hnl-*")
	if err != nil {
		return err
	}
	defer os.Remove(f.Name())
	if _, err = f.Write(b); err != nil {
		f.Close()
		return err
	}
	if err = f.Close(); err != nil {
		return err
	}
	return os.Rename(f.Name(), path)
}
func backed(path string, b []byte) error {
	old, err := os.ReadFile(path)
	if err == nil {
		if bytes.Equal(old, b) {
			return nil
		}
		if err = put(path+".hnl-backup-"+time.Now().Format("20060102-150405.000000000"), old); err != nil {
			return err
		}
	} else if !os.IsNotExist(err) {
		return err
	}
	return put(path, b)
}
func jsonConfig(path, exe string) error {
	var cfg M
	raw, err := os.ReadFile(path)
	if os.IsNotExist(err) {
		cfg = M{}
	} else if err != nil {
		return err
	} else {
		d := json.NewDecoder(bytes.NewReader(bytes.TrimPrefix(raw, []byte{0xef, 0xbb, 0xbf})))
		d.UseNumber()
		if err = d.Decode(&cfg); err != nil || cfg == nil {
			return errors.New("Existing JSON invalid; unchanged")
		}
		var extra any
		if d.Decode(&extra) != io.EOF {
			return errors.New("Existing JSON has extra data; unchanged")
		}
	}
	servers := M{}
	if v, ok := cfg["mcpServers"]; ok {
		var b bool
		servers, b = v.(map[string]any)
		if !b || servers == nil {
			return errors.New("Existing mcpServers invalid; unchanged")
		}
	}
	entry := M{"command": exe, "args": []string{"--mcp"}}
	if old, ok := servers["hnl_cad"]; ok {
		ob, _ := json.Marshal(old)
		nb, _ := json.Marshal(entry)
		if bytes.Equal(ob, nb) {
			return nil
		}
		return errors.New("hnl_cad already exists with different settings; unchanged")
	}
	servers["hnl_cad"] = entry
	cfg["mcpServers"] = servers
	b, err := json.MarshalIndent(cfg, "", "  ")
	if err != nil {
		return err
	}
	return backed(path, append(b, '\n'))
}
func tomlConfig(path, exe string) error {
	b, err := os.ReadFile(path)
	if err != nil && !os.IsNotExist(err) {
		return err
	}
	q, _ := json.Marshal(exe)
	section := "[mcp_servers.hnl_cad]\ncommand = " + string(q) + "\nargs = [\"--mcp\"]\n"
	if strings.Contains(string(b), "hnl_cad") {
		if strings.Contains(string(b), section) {
			return nil
		}
		return errors.New("hnl_cad already exists; unchanged")
	}
	return backed(path, append(append(b, []byte("\n\n# HNL CAD MCP Pro TEST\n")...), []byte(section)...))
}

type optionalConfigError struct{ n int }

func (e optionalConfigError) Error() string {
	return fmt.Sprintf("CAD bundle installed; %d AI config(s) skipped; see messages", e.n)
}

func install() error { return installSelected(7) }

func installSelected(mask int) error { return installSelectedFrom(mask, nil, os.Stdout) }

func installSelectedFrom(mask int, payload []byte, log io.Writer) error {
	if mask < 0 || mask > 7 {
		return errors.New("Invalid AI selection")
	}
	if runtime.GOOS != "windows" {
		return errors.New("Windows only")
	}
	if err := checkInstallProcesses(); err != nil {
		return err
	}
	app := os.Getenv("APPDATA")
	local := os.Getenv("LOCALAPPDATA")
	home, err := os.UserHomeDir()
	if app == "" || local == "" || err != nil {
		return errors.New("Missing Windows profile")
	}
	src, err := os.Executable()
	if err != nil {
		return err
	}
	codex := os.Getenv("CODEX_HOME")
	if codex == "" {
		codex = filepath.Join(home, ".codex")
	}
	built, err := compilePalettes(local, log)
	if err != nil {
		return err
	}
	manifest, files, err := preparePalettes(app, built)
	if err != nil {
		return err
	}
	return installIntoManifest(mask, payload, log, app, local, home, codex, src, manifest, files...)
}

// installInto performs only file operations. Explicit directories support isolated regression tests.
func installInto(mask int, payload []byte, log io.Writer, app, local, home, codex, src string) error {
	return installIntoManifest(mask, payload, log, app, local, home, codex, src, bundle)
}

func installIntoManifest(mask int, payload []byte, log io.Writer, app, local, home, codex, src string, manifest []byte, paletteFiles ...coreFile) error {
	dir := filepath.Join(local, "HNL", "CAD MCP Pro")
	var err error
	if err = os.MkdirAll(dir, 0700); err != nil {
		return fmt.Errorf("Create HNL directory %s: %w", dir, err)
	}
	if err = os.MkdirAll(filepath.Join(dir, "sessions"), 0700); err != nil {
		return err
	}
	fmt.Fprintln(log, "HNL directory:", dir)
	exe := filepath.Join(dir, "HNL-CAD-MCP.exe")
	files := append([]coreFile(nil), paletteFiles...)
	if payload != nil || !strings.EqualFold(src, exe) {
		if payload == nil {
			payload, err = os.ReadFile(src)
			if err != nil {
				return fmt.Errorf("Read installer payload: %w", err)
			}
		}
		files = append(files, coreFile{exe, payload})
	}
	root := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	files = append(files, coreFile{filepath.Join(root, "Contents", "hnl.lsp"), lisp}, coreFile{filepath.Join(root, "Contents", "hnl-ai.dcl"), cadDialog}, coreFile{filepath.Join(root, "Contents", "HNL-CAD-MCP.ico"), logo}, coreFile{filepath.Join(root, "PackageContents.xml"), manifest})
	// Revoke external write authorization before any upgrade, including failed upgrades.
	if err = os.Remove(filepath.Join(dir, "write.enabled")); err != nil && !os.IsNotExist(err) {
		return err
	}
	if err = applyCoreFiles(files, log, backed); err != nil {
		return err
	}
	fmt.Fprintln(log, "AutoCAD bundle:", root, "\nMCP executable:", exe)
	return configureMCPClients(mask, log, app, home, codex, exe)
}

// Config-only path for Inno Setup: never compile, copy a DLL or modify the bundle.
func configureMCPClients(mask int, log io.Writer, app, home, codex, exe string) error {
	if mask < 0 || mask > 7 {
		return errors.New("Invalid AI selection")
	}
	if mask == 0 {
		return nil
	}
	for _, p := range []string{app, home, codex, exe} {
		if !filepath.IsAbs(p) {
			return errors.New("Invalid profile or engine path")
		}
	}
	if info, err := os.Stat(exe); err != nil || !info.Mode().IsRegular() {
		return errors.New("Installed engine missing")
	}
	failed := 0
	for i, c := range []struct {
		name, path string
		fn         func(string, string) error
	}{{"Claude Desktop", filepath.Join(app, "Claude", "claude_desktop_config.json"), jsonConfig}, {"Gemini CLI", filepath.Join(home, ".gemini", "settings.json"), jsonConfig}, {"Codex local", filepath.Join(codex, "config.toml"), tomlConfig}} {
		if mask&(1<<i) == 0 {
			continue
		}
		if e := c.fn(c.path, exe); e != nil {
			fmt.Fprintf(log, "%s: SKIP - %v\n", c.name, e)
			failed++
		} else {
			fmt.Fprintf(log, "%s: OK\n", c.name)
		}
	}
	if failed > 0 {
		return optionalConfigError{failed}
	}
	return nil
}

func verifyBytes(path string, expected []byte) error {
	actual, err := os.ReadFile(path)
	if err != nil {
		return fmt.Errorf("Verify %s: %w", path, err)
	}
	if !bytes.Equal(actual, expected) {
		return fmt.Errorf("Verify %s: bytes differ", path)
	}
	return nil
}
