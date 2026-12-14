package main

import (
	"bytes"
	"errors"
	"os"
	"path/filepath"
	"strings"
	"testing"
)

func TestInstallFilesAndUpgrade(t *testing.T) {
	root := t.TempDir()
	app := filepath.Join(root, "roaming")
	local := filepath.Join(root, "local")
	home := filepath.Join(root, "home")
	codex := filepath.Join(home, ".codex")
	src := filepath.Join(root, "unused.exe")
	payload := []byte("test fixture, not an executable")
	var log bytes.Buffer
	if e := installInto(0, payload, &log, app, local, home, codex, src); e != nil {
		t.Fatal(e)
	}
	exe := filepath.Join(local, "HNL", "CAD MCP Pro", "HNL-CAD-MCP.exe")
	bundleRoot := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	for _, f := range []struct {
		path string
		b    []byte
	}{{exe, payload}, {filepath.Join(bundleRoot, "PackageContents.xml"), bundle}, {filepath.Join(bundleRoot, "Contents", "hnl.lsp"), lisp}, {filepath.Join(bundleRoot, "Contents", "hnl-ai.dcl"), cadDialog}, {filepath.Join(bundleRoot, "Contents", "HNL-CAD-MCP.ico"), logo}} {
		if e := verifyBytes(f.path, f.b); e != nil {
			t.Fatal(e)
		}
	}
	config := filepath.Join(app, "Claude", "claude_desktop_config.json")
	if _, e := os.Stat(config); !os.IsNotExist(e) {
		t.Fatalf("optional config unexpectedly created: %v", e)
	}
	if e := put(filepath.Join(filepath.Dir(exe), "write.enabled"), []byte("old flag")); e != nil {
		t.Fatal(e)
	}
	if e := installInto(1, []byte("upgrade"), &log, app, local, home, codex, src); e != nil {
		t.Fatal(e)
	}
	if e := verifyBytes(exe, []byte("upgrade")); e != nil {
		t.Fatal(e)
	}
	backups, _ := filepath.Glob(exe + ".hnl-backup-*")
	if len(backups) != 1 {
		t.Fatalf("want one backup: %v", backups)
	}
	if e := verifyBytes(backups[0], payload); e != nil {
		t.Fatal(e)
	}
	if _, e := os.Stat(filepath.Join(filepath.Dir(exe), "write.enabled")); !os.IsNotExist(e) {
		t.Fatal("old write permission retained")
	}
	if b, e := os.ReadFile(config); e != nil || !strings.Contains(string(b), "hnl_cad") {
		t.Fatalf("config: %s %v", b, e)
	}
	if e := installInto(1, []byte("upgrade"), &log, app, local, home, codex, src); e != nil {
		t.Fatal(e)
	}
}
func TestInstallReportsOptionalAndCoreFailures(t *testing.T) {
	root := t.TempDir()
	app := filepath.Join(root, "app")
	local := filepath.Join(root, "local")
	home := filepath.Join(root, "home")
	codex := filepath.Join(home, ".codex")
	var log bytes.Buffer
	path := filepath.Join(app, "Claude", "claude_desktop_config.json")
	if e := put(path, []byte("invalid JSON")); e != nil {
		t.Fatal(e)
	}
	e := installInto(1, []byte("fixture"), &log, app, local, home, codex, "unused.exe")
	var opt optionalConfigError
	if !errors.As(e, &opt) || opt.n != 1 {
		t.Fatalf("want optional failure: %v", e)
	}
	if e = verifyBytes(path, []byte("invalid JSON")); e != nil {
		t.Fatal(e)
	}
	bad := filepath.Join(root, "bad")
	if e = put(bad, []byte("not a directory")); e != nil {
		t.Fatal(e)
	}
	e = installInto(0, []byte("fixture"), &log, app, bad, home, codex, "unused.exe")
	if e == nil || !strings.Contains(e.Error(), "Create HNL directory") {
		t.Fatalf("want core path error: %v", e)
	}
}

func TestConfigOnlyPreservesCADAndExistingAI(t *testing.T) {
	root := t.TempDir()
	app := filepath.Join(root, "app")
	home := filepath.Join(root, "home")
	codex := filepath.Join(home, ".codex")
	exe := filepath.Join(root, "engine.exe")
	var log bytes.Buffer
	manifest := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle", "PackageContents.xml")
	if e := put(manifest, []byte("existing manifest")); e != nil {
		t.Fatal(e)
	}
	if e := put(exe, []byte("engine fixture")); e != nil {
		t.Fatal(e)
	}
	claude := filepath.Join(app, "Claude", "claude_desktop_config.json")
	original := []byte(`{"mcpServers":{"hnl_cad":{"command":"other.exe"}}}`)
	if e := put(claude, original); e != nil {
		t.Fatal(e)
	}
	e := configureMCPClients(7, &log, app, home, codex, exe)
	var opt optionalConfigError
	if !errors.As(e, &opt) || opt.n != 1 {
		t.Fatal(e)
	}
	if e := verifyBytes(claude, original); e != nil {
		t.Fatal(e)
	}
	if e := verifyBytes(manifest, []byte("existing manifest")); e != nil {
		t.Fatal(e)
	}
	if e := verifyBytes(exe, []byte("engine fixture")); e != nil {
		t.Fatal(e)
	}
	for _, f := range []string{filepath.Join(home, ".gemini", "settings.json"), filepath.Join(codex, "config.toml")} {
		b, e := os.ReadFile(f)
		if e != nil || !strings.Contains(string(b), "hnl_cad") {
			t.Fatal(f, e)
		}
	}
}
func TestConfigOnlyRejectsMissingEngineAndInvalidMask(t *testing.T) {
	d := t.TempDir()
	var log bytes.Buffer
	for _, mask := range []int{-1, 1, 8} {
		if e := configureMCPClients(mask, &log, d, d, d, filepath.Join(d, "missing.exe")); e == nil {
			t.Fatal("accepted", mask)
		}
	}
	if len(log.Bytes()) != 0 {
		t.Fatal("unexpected changes")
	}
}
