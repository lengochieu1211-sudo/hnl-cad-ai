//go:build windows

package main

import (
	"context"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"strings"
	"syscall"
	"time"
)

// Compile against actual installed AutoCAD managed assemblies, not fake stubs.
// Supported by this candidate: desktop AutoCAD 2023/2024 (.NET Framework 4.8).
func compilePalettes(local string, log io.Writer) (map[string][]byte, error) {
	root := os.Getenv("SystemRoot")
	if root == "" {
		root = `C:\Windows`
	}
	csc := filepath.Join(root, "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe")
	if _, e := os.Stat(csc); e != nil {
		return nil, fmt.Errorf("Không tìm thấy trình biên dịch .NET Framework 4.x: %s", csc)
	}
	tmp, e := os.MkdirTemp(local, "hnl-palette-build-")
	if e != nil {
		return nil, e
	}
	defer os.RemoveAll(tmp)
	src := filepath.Join(tmp, "Palette.cs")
	img := filepath.Join(tmp, "logo.png")
	if e = os.WriteFile(src, paletteSource, 0600); e != nil {
		return nil, e
	}
	if e = os.WriteFile(img, paletteLogo, 0600); e != nil {
		return nil, e
	}
	built := map[string][]byte{}
	for _, item := range []struct{ year, series string }{{"2023", "R24.2"}, {"2024", "R24.3"}} {
		paths := []string{filepath.Join(os.Getenv("ProgramFiles"), "Autodesk", "AutoCAD "+item.year)}
		// Registry's AcadLocation handles non-default installation directories.
		reg := filepath.Join(root, "System32", "reg.exe")
		for _, hive := range []string{"HKLM", "HKCU"} {
			ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
			cmd := exec.CommandContext(ctx, reg, "query", hive+`\SOFTWARE\Autodesk\AutoCAD\`+item.series, "/s", "/v", "AcadLocation", "/reg:64")
			cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
			out, _ := cmd.Output()
			cancel()
			for _, line := range strings.Split(string(out), "\n") {
				if i := strings.Index(line, "REG_SZ"); i >= 0 && strings.Contains(line, "AcadLocation") {
					paths = append(paths, strings.TrimSpace(line[i+6:]))
				}
			}
		}
		found := ""
		for _, p := range paths {
			if !filepath.IsAbs(p) {
				continue
			}
			valid := true
			for _, n := range []string{"acad.exe", "AcMgd.dll", "AcDbMgd.dll", "AcCoreMgd.dll"} {
				if _, e := os.Stat(filepath.Join(p, n)); e != nil {
					valid = false
					break
				}
			}
			if valid {
				found = p
				break
			}
		}
		if found == "" {
			continue
		}
		fmt.Fprintln(log, "Native Palette: AutoCAD", item.year, found)
		dest := filepath.Join(tmp, "Hnl.CadMcp.Palette."+item.year+".dll")
		args := []string{"/nologo", "/target:library", "/platform:x64", "/optimize+", "/codepage:65001", "/out:" + dest, "/resource:" + img + ",HNL.Logo.png", "/reference:System.dll", "/reference:System.Core.dll", "/reference:System.Drawing.dll", "/reference:System.Windows.Forms.dll", "/reference:System.Web.Extensions.dll"}
		for _, name := range []string{"WindowsBase.dll", "PresentationCore.dll", "PresentationFramework.dll", "System.Xaml.dll"} {
			for _, folder := range []string{filepath.Dir(csc), filepath.Join(filepath.Dir(csc), "WPF")} {
				ref := filepath.Join(folder, name)
				if _, err := os.Stat(ref); err == nil {
					args = append(args, "/reference:"+ref)
					break
				}
			}
		}
		for _, name := range []string{"AcMgd.dll", "AcDbMgd.dll", "AcCoreMgd.dll"} {
			args = append(args, "/reference:"+filepath.Join(found, name))
		}
		args = append(args, src)
		ctx, cancel := context.WithTimeout(context.Background(), 90*time.Second)
		cmd := exec.CommandContext(ctx, csc, args...)
		cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
		out, err := cmd.CombinedOutput()
		cancel()
		fmt.Fprintln(log, string(out))
		if err != nil {
			return nil, fmt.Errorf("Build Palette AutoCAD %s thất bại. Xem nhật ký cài đặt: %w", item.year, err)
		}
		b, err := os.ReadFile(dest)
		if err != nil || len(b) < 1024 {
			return nil, fmt.Errorf("Thiếu DLL Palette %s", item.year)
		}
		built[item.year] = b
	}
	if len(built) == 0 {
		return nil, fmt.Errorf("Bản TEST Palette hỗ trợ AutoCAD 2023/2024 x64. Không tìm thấy thư mục CAD có đủ DLL chính thức. Không thay thế bản cài hiện tại.")
	}
	return built, nil
}
