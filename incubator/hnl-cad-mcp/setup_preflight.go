package main

import (
	"fmt"
	"os"
	"path/filepath"
	"time"
)

// Only installer-owned files; never copy AI settings, logs, tokens, or DWGs.
func backupInstallerFiles(app, local string) (string, error) {
	if !filepath.IsAbs(app) || !filepath.IsAbs(local) {
		return "", fmt.Errorf("Windows profile path missing or invalid")
	}
	base := filepath.Join(local, "HNL", "CAD MCP Pro")
	bundle := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	owned := []struct{ source, rel string }{{filepath.Join(base, "HNL-CAD-MCP.exe"), "Engine/HNL-CAD-MCP.exe"}}
	for _, rel := range []string{"PackageContents.xml", "Contents/2023/Hnl.CadMcp.Palette.dll", "Contents/2024/Hnl.CadMcp.Palette.dll", "Contents/hnl.lsp", "Contents/hnl-ai.dcl", "Contents/HNL-CAD-MCP.ico"} {
		owned = append(owned, struct{ source, rel string }{filepath.Join(bundle, filepath.FromSlash(rel)), "Bundle/" + rel})
	}
	var dir string
	for _, item := range owned {
		b, e := os.ReadFile(item.source)
		if os.IsNotExist(e) {
			continue
		}
		if e != nil {
			return dir, e
		}
		if dir == "" {
			dir = filepath.Join(base, "backups", "pre-inno-"+time.Now().Format("20060102-150405.000000000"))
			if e = os.MkdirAll(dir, 0700); e != nil {
				return dir, e
			}
		}
		dst := filepath.Join(dir, filepath.FromSlash(item.rel))
		if e = put(dst, b); e != nil {
			return dir, e
		}
		if e = verifyBytes(dst, b); e != nil {
			return dir, e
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
