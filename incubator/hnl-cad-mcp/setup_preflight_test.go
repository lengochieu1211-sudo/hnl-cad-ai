package main

import (
	"os"
	"path/filepath"
	"testing"
)

func TestInnoBackupPreservesOnlyOwnedFiles(t *testing.T) {
	app, local := t.TempDir(), t.TempDir()
	base := filepath.Join(local, "HNL", "CAD MCP Pro")
	root := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	for p, v := range map[string]string{filepath.Join(base, "HNL-CAD-MCP.exe"): "engine", filepath.Join(root, "PackageContents.xml"): "manifest", filepath.Join(base, "private-key.txt"): "secret", filepath.Join(base, "write.enabled"): "yes"} {
		if e := put(p, []byte(v)); e != nil {
			t.Fatal(e)
		}
	}
	dir, e := backupInstallerFiles(app, local)
	if e != nil {
		t.Fatal(e)
	}
	for p, v := range map[string]string{"Engine/HNL-CAD-MCP.exe": "engine", "Bundle/PackageContents.xml": "manifest"} {
		if e = verifyBytes(filepath.Join(dir, filepath.FromSlash(p)), []byte(v)); e != nil {
			t.Fatal(e)
		}
	}
	if _, e = os.Stat(filepath.Join(dir, "Engine", "private-key.txt")); !os.IsNotExist(e) {
		t.Fatal("secret included")
	}
	if e = revokeInstallerWrite(local); e != nil {
		t.Fatal(e)
	}
	if _, e = os.Stat(filepath.Join(base, "write.enabled")); !os.IsNotExist(e) {
		t.Fatal("write permission not revoked")
	}
	if e = verifyBytes(filepath.Join(base, "private-key.txt"), []byte("secret")); e != nil {
		t.Fatal(e)
	}
}
func TestInnoBackupRejectsRelativePaths(t *testing.T) {
	if _, e := backupInstallerFiles("", t.TempDir()); e == nil {
		t.Fatal("accepted relative profile")
	}
	if e := revokeInstallerWrite(""); e == nil {
		t.Fatal("accepted relative profile")
	}
}
