package main

import (
	"bytes"
	"fmt"
	"io"
	"os"
	"path/filepath"
	"strings"
	"time"
)

// A generous per-file bound for the engine, palette DLLs and support files.
// This is not a bound on all profile data: only the fixed owned list is read.
const installerBackupFileLimit int64 = 64 << 20

// Walk only the path below the caller's profile root. Do not follow links or
// non-directory entries reported by Lstat. The root itself must be a directory.
// This does not authenticate profile roots, hard links, all Windows reparse
// point types, or defeat concurrent same-user filesystem replacement.
func installerBackupDirectory(root, dir string, create bool) error {
	rel, err := filepath.Rel(root, dir)
	if err != nil || rel == ".." || filepath.IsAbs(rel) || strings.HasPrefix(rel, ".."+string(filepath.Separator)) {
		return fmt.Errorf("Installer backup path outside profile")
	}
	current := root
	check := func(path string, allowCreate bool) error {
		info, e := os.Lstat(path)
		if os.IsNotExist(e) && allowCreate {
			if e = os.Mkdir(path, 0700); e != nil && !os.IsExist(e) {
				return e
			}
			info, e = os.Lstat(path)
		}
		if e != nil {
			return e
		}
		if !info.IsDir() || info.Mode()&os.ModeSymlink != 0 {
			return fmt.Errorf("Unsafe installer backup directory: %s", path)
		}
		return nil
	}
	if err = check(current, false); err != nil {
		return err
	}
	if rel == "." {
		return nil
	}
	for _, part := range strings.Split(rel, string(filepath.Separator)) {
		current = filepath.Join(current, part)
		if err = check(current, create); err != nil {
			return err
		}
	}
	return nil
}

// Refuse direct links, special files, oversized files, and detected changes
// between Lstat, open, bounded read and the final identity check.
func readInstallerBackupFile(path string) ([]byte, error) {
	reject := func() error { return fmt.Errorf("Unsafe, oversized or changed installer backup file: %s", path) }
	info, err := os.Lstat(path)
	if err != nil {
		return nil, err
	}
	if !info.Mode().IsRegular() || info.Size() > installerBackupFileLimit {
		return nil, reject()
	}
	f, err := os.Open(path)
	if err != nil {
		return nil, reject()
	}
	defer f.Close()
	stable := func(current os.FileInfo, e error) bool {
		return e == nil && current.Mode().IsRegular() && os.SameFile(info, current) &&
			current.Size() == info.Size() && current.ModTime().Equal(info.ModTime())
	}
	if !stable(f.Stat()) {
		return nil, reject()
	}
	b, err := io.ReadAll(io.LimitReader(f, installerBackupFileLimit+1))
	if err != nil || int64(len(b)) != info.Size() || !stable(f.Stat()) || !stable(os.Lstat(path)) {
		return nil, reject()
	}
	return b, nil
}

// Only installer-owned files; never copy AI settings, logs, tokens, or DWGs.
// A missing owned file is normal for fresh installs; unsafe existing entries
// fail the preflight instead of being treated as missing.
func backupInstallerFiles(app, local string) (string, error) {
	if !filepath.IsAbs(app) || !filepath.IsAbs(local) {
		return "", fmt.Errorf("Windows profile path missing or invalid")
	}
	base := filepath.Join(local, "HNL", "CAD MCP Pro")
	bundle := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	owned := []struct{ root, source, rel string }{{local, filepath.Join(base, "HNL-CAD-MCP.exe"), "Engine/HNL-CAD-MCP.exe"}}
	for _, rel := range []string{"PackageContents.xml", "Contents/2023/Hnl.CadMcp.Palette.dll", "Contents/2024/Hnl.CadMcp.Palette.dll", "Contents/hnl.lsp", "Contents/hnl-ai.dcl", "Contents/HNL-CAD-MCP.ico"} {
		owned = append(owned, struct{ root, source, rel string }{app, filepath.Join(bundle, filepath.FromSlash(rel)), "Bundle/" + rel})
	}
	var dir string
	for _, item := range owned {
		if e := installerBackupDirectory(item.root, filepath.Dir(item.source), false); e != nil {
			if os.IsNotExist(e) {
				continue
			}
			return dir, e
		}
		b, e := readInstallerBackupFile(item.source)
		if os.IsNotExist(e) {
			continue
		}
		if e != nil {
			return dir, e
		}
		if dir == "" {
			root := filepath.Join(base, "backups")
			if e = installerBackupDirectory(local, root, true); e != nil {
				return dir, e
			}
			dir, e = os.MkdirTemp(root, "pre-inno-"+time.Now().Format("20060102-150405.000000000")+"-")
			if e != nil {
				return dir, e
			}
		}
		dst := filepath.Join(dir, filepath.FromSlash(item.rel))
		if e = installerBackupDirectory(local, filepath.Dir(dst), true); e != nil {
			return dir, e
		}
		if e = put(dst, b); e != nil {
			return dir, e
		}
		verified, e := readInstallerBackupFile(dst)
		if e != nil || !bytes.Equal(verified, b) {
			return dir, fmt.Errorf("Installer backup verification failed: %s", dst)
		}
	}
	return dir, nil
}
func revokeInstallerWrite(local string) error {
	if !filepath.IsAbs(local) {
		return fmt.Errorf("Windows profile path missing or invalid")
	}
	e := os.Remove(filepath.Join(local, "HNL", "CAD MCP Pro", "write.enabled"))
	if os.IsNotExist(e) {
		return nil
	}
	return e
}
func setupPreflight(backup bool) int {
	if e := checkInstallProcesses(); e != nil {
		fmt.Fprintln(os.Stderr, e)
		return 2
	}
	local := os.Getenv("LOCALAPPDATA")
	if backup {
		d, e := backupInstallerFiles(os.Getenv("APPDATA"), local)
		if e != nil {
			fmt.Fprintln(os.Stderr, e)
			return 3
		}
		fmt.Println("Backup:", d)
	}
	if e := revokeInstallerWrite(local); e != nil {
		fmt.Fprintln(os.Stderr, e)
		return 3
	}
	return 0
}
