package main

import (
	"os"
	"path/filepath"
	"runtime"
	"testing"
)

func TestInstallerBackupGuard(t *testing.T) {
	profiles := func(t *testing.T) (app, local, base, engine string) {
		t.Helper()
		app, local = t.TempDir(), t.TempDir()
		base = filepath.Join(local, "HNL", "CAD MCP Pro")
		engine = filepath.Join(base, "HNL-CAD-MCP.exe")
		return
	}
	mkdir := func(t *testing.T, path string) {
		t.Helper()
		if err := os.MkdirAll(path, 0700); err != nil { t.Fatal(err) }
	}
	link := func(t *testing.T, target, path string) {
		t.Helper()
		if err := os.Symlink(target, path); err != nil {
			if runtime.GOOS == "windows" { t.Skipf("Windows symlink fixture unavailable: %v", err) }
			t.Fatal(err)
		}
	}
	reject := func(t *testing.T, app, local, base string) {
		t.Helper()
		dir, err := backupInstallerFiles(app, local)
		if err == nil || dir != "" { t.Fatal("unsafe input not rejected before backup", err) }
		dirs, e := filepath.Glob(filepath.Join(base, "backups", "pre-inno-*"))
		if e != nil || len(dirs) != 0 { t.Fatal("unexpected backup directory", e) }
	}
	t.Run("fresh install", func(t *testing.T) {
		app, local, base, _ := profiles(t)
		dir, err := backupInstallerFiles(app, local)
		if err != nil || dir != "" { t.Fatal(dir, err) }
		if _, err = os.Lstat(base); !os.IsNotExist(err) { t.Fatal("fresh install created backup directories") }
	})
	t.Run("manifest only fresh local tree", func(t *testing.T) {
		app, local, _, _ := profiles(t)
		manifest := filepath.Join(app,"Autodesk","ApplicationPlugins","HNL.CadMcp.bundle","PackageContents.xml")
		if err := put(manifest, []byte("fixture manifest")); err != nil { t.Fatal(err) }
		dir, err := backupInstallerFiles(app, local)
		if err != nil || dir == "" { t.Fatal(dir, err) }
		if err = verifyBytes(filepath.Join(dir,"Bundle","PackageContents.xml"), []byte("fixture manifest")); err != nil { t.Fatal(err) }
	})
	t.Run("oversized regular file", func(t *testing.T) {
		app, local, base, engine := profiles(t)
		if err := put(engine, []byte("fixture")); err != nil { t.Fatal(err) }
		if err := os.Truncate(engine, installerBackupFileLimit+1); err != nil { t.Fatal(err) }
		reject(t, app, local, base)
		info, err := os.Stat(engine)
		if err != nil || info.Size() != installerBackupFileLimit+1 { t.Fatal("source changed", err) }
	})
	t.Run("directory instead of engine", func(t *testing.T) {
		app, local, base, engine := profiles(t)
		mkdir(t, engine)
		reject(t, app, local, base)
	})
	t.Run("direct file link", func(t *testing.T) {
		app, local, base, engine := profiles(t)
		target := filepath.Join(t.TempDir(),"private.txt")
		if err := put(target, []byte("synthetic private data")); err != nil { t.Fatal(err) }
		mkdir(t, base)
		link(t, target, engine)
		reject(t, app, local, base)
		if err := verifyBytes(target, []byte("synthetic private data")); err != nil { t.Fatal(err) }
	})
	t.Run("dangling file link not missing", func(t *testing.T) {
		app, local, base, engine := profiles(t)
		mkdir(t, base)
		link(t, filepath.Join(t.TempDir(),"missing.txt"), engine)
		reject(t, app, local, base)
	})
	t.Run("linked source ancestor", func(t *testing.T) {
		app, local, base, _ := profiles(t)
		target := t.TempDir()
		if err := put(filepath.Join(target,"HNL-CAD-MCP.exe"), []byte("fixture outside profile")); err != nil { t.Fatal(err) }
		mkdir(t, filepath.Dir(base))
		link(t, target, base)
		reject(t, app, local, base)
	})
	t.Run("linked destination ancestor", func(t *testing.T) {
		app, local, base, engine := profiles(t)
		if err := put(engine, []byte("fixture engine")); err != nil { t.Fatal(err) }
		target := t.TempDir()
		link(t,target,filepath.Join(base,"backups"))
		reject(t, app, local, base)
		entries, err := os.ReadDir(target)
		if err != nil || len(entries) != 0 { t.Fatal("wrote outside backup root", err) }
	})
	t.Run("outside root refused", func(t *testing.T) {
		root := t.TempDir()
		if err := installerBackupDirectory(root,filepath.Join(root,"..","outside"),true); err == nil { t.Fatal("path traversal accepted") }
	})
	t.Run("previous backup retained", func(t *testing.T) {
		app, local, _, engine := profiles(t)
		if err := put(engine, []byte("fixture one")); err != nil { t.Fatal(err) }
		first, err := backupInstallerFiles(app, local)
		if err != nil { t.Fatal(err) }
		if err = put(engine, []byte("fixture two")); err != nil { t.Fatal(err) }
		second, err := backupInstallerFiles(app, local)
		if err != nil || first == second || first == "" || second == "" { t.Fatal("backup did not get new directory", err) }
		if err = verifyBytes(filepath.Join(first,"Engine","HNL-CAD-MCP.exe"),[]byte("fixture one")); err != nil { t.Fatal(err) }
		if err = verifyBytes(filepath.Join(second,"Engine","HNL-CAD-MCP.exe"),[]byte("fixture two")); err != nil { t.Fatal(err) }
	})
}
