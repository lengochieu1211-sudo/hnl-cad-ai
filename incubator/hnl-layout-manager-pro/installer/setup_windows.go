//go:build windows && amd64

package main

import (
	"bytes"
	"crypto/sha256"
	"debug/pe"
	"embed"
	"errors"
	"fmt"
	"io"
	"os"
	"os/exec"
	"path/filepath"
	"runtime"
	"strings"
	"syscall"
	"unsafe"
)

//go:embed payload/*
var payload embed.FS
var kernel = syscall.NewLazyDLL("kernel32.dll")
var version = syscall.NewLazyDLL("version.dll")
var user = syscall.NewLazyDLL("user32.dll")

func ptr(s string) *uint16 { p, _ := syscall.UTF16PtrFromString(s); return p }
func msg(body string, flags uintptr) uintptr {
	r, _, _ := user.NewProc("MessageBoxW").Call(0, uintptr(unsafe.Pointer(ptr(body))), uintptr(unsafe.Pointer(ptr("HNL Tool - Layout Manager Pro | TEST"))), flags)
	return r
}
func fileVersion(p string) (uint32, uint32, error) {
	var handle uint32
	n, _, _ := version.NewProc("GetFileVersionInfoSizeW").Call(uintptr(unsafe.Pointer(ptr(p))), uintptr(unsafe.Pointer(&handle)))
	if n == 0 || n > 16*1024*1024 {
		return 0, 0, errors.New("cannot read CAD DLL version")
	}
	b := make([]byte, n)
	r, _, _ := version.NewProc("GetFileVersionInfoW").Call(uintptr(unsafe.Pointer(ptr(p))), 0, n, uintptr(unsafe.Pointer(&b[0])))
	if r == 0 {
		return 0, 0, errors.New("cannot read version resource")
	}
	var data unsafe.Pointer
	var size uint32
	r, _, _ = version.NewProc("VerQueryValueW").Call(uintptr(unsafe.Pointer(&b[0])), uintptr(unsafe.Pointer(ptr(`\`))), uintptr(unsafe.Pointer(&data)), uintptr(unsafe.Pointer(&size)))
	if r == 0 || size < 16 || data == nil {
		return 0, 0, errors.New("invalid version resource")
	}
	v := (*[4]uint32)(data)
	if v[0] != 0xFEEF04BD {
		return 0, 0, errors.New("invalid version signature")
	}
	major, minor := v[2]>>16, v[2]&65535
	runtime.KeepAlive(b)
	return major, minor, nil
}
func exists(p string) bool { _, e := os.Stat(p); return e == nil }
func noCAD() error {
	sys := os.Getenv("SystemRoot")
	if !filepath.IsAbs(sys) {
		return errors.New("SystemRoot unavailable")
	}
	cmd := exec.Command(filepath.Join(sys, "System32", "tasklist.exe"), "/FI", "IMAGENAME eq acad.exe", "/FO", "CSV", "/NH")
	cmd.SysProcAttr = &syscall.SysProcAttr{HideWindow: true, CreationFlags: 0x08000000}
	out, e := cmd.CombinedOutput()
	if e != nil {
		return fmt.Errorf("cannot check AutoCAD process: %w", e)
	}
	if strings.Contains(strings.ToLower(string(out)), `"acad.exe"`) {
		return errors.New("Close all AutoCAD windows before installing")
	}
	return nil
}

type installTarget struct {
	t                     Target
	dir, tfm, stage, dest, previousFingerprint string
}

func run(log io.Writer, options setupOptions, inspect bool) error {
	if e := noCAD(); e != nil {
		return e
	}
	pf := os.Getenv("ProgramFiles")
	app := os.Getenv("APPDATA")
	if !filepath.IsAbs(app) {
		return errors.New("Windows folders unavailable")
	}
	raw, e := payload.ReadFile("payload/compatibility.csv")
	if e != nil {
		return e
	}
	ts, e := targets(bytes.NewReader(raw))
	if e != nil {
		return e
	}
	root := filepath.Join(app, "Autodesk", "ApplicationPlugins")
	if _, err := os.Lstat(filepath.Join(root, "HNL.LayoutManager.bundle")); !os.IsNotExist(err) {
		return errors.New("Previous HNL Layout bundle exists. Remove or move the old Layout-only bundle before installing TEST; do not remove HCF/HCE/AI CAD.")
	}
	var compiled map[string]CompiledEntry
	if offline {
		index, err := payload.ReadFile("payload/compiled/index.json")
		if err != nil {
			return fmt.Errorf("offline package missing: %w", err)
		}
		compiled, err = compiledIndex(index, ts, false)
		if err != nil {
			return err
		}
		for _, entry := range compiled {
			if _, err = checkedDLL(payload, entry); err != nil {
				return err
			}
		}
		fmt.Fprintf(log, "Offline precompiled variants: %d/%d\n", len(compiled), len(expectedTargets(ts)))
	}
	plans := []installTarget{}
	var skipped []string
	matches, e := discoverCAD(ts, log, options.manual, options.candidates)
	if e != nil { return e }
	for _, m := range matches {
		t,dir,tfm := m.Target,m.Dir,m.Framework
		if offline {
			if _, ok := compiled[targetKey(t.Year, tfm)]; !ok {
				skipped = append(skipped, fmt.Sprintf("AutoCAD %d (%s): không có DLL phù hợp trong bộ cài này", t.Year, tfm))
				continue
			}
		}
		dest := filepath.Join(root, bundleName(t))
		previous := ""
		if _, err := os.Lstat(dest); !os.IsNotExist(err) {
			previous, e = existingOwnedBundle(dest,t)
			if e != nil {
				skipped = append(skipped,fmt.Sprintf("AutoCAD %d: bundle TEST hiện có không xác minh được (%v). Không ghi đè.",t.Year,e))
				continue
			}
		}
		plans = append(plans, installTarget{t: t, dir: dir, tfm: tfm, dest: dest, previousFingerprint:previous})
	}
	if len(skipped) > 0 { fmt.Fprintln(log,"Skipped:", strings.Join(skipped,"; ")) }
	if len(plans)==0 { return fmt.Errorf("Đã phát hiện AutoCAD nhưng chưa thể cài:\n%s", strings.Join(skipped,"\n")) }
	dotnet := filepath.Join(pf, "dotnet", "dotnet.exe")
	if !offline {
		if !exists(dotnet) {
			return errors.New("Microsoft .NET SDK 10 x64 is required; install from Microsoft first")
		}
		out, e := exec.Command(dotnet, "--list-sdks").CombinedOutput()
		if e != nil {
			return fmt.Errorf("dotnet SDK check: %w", e)
		}
		sdk := false
		for _, line := range strings.Split(string(out), "\n") {
			if strings.HasPrefix(line, "10.") {
				sdk = true
			}
		}
		if !sdk {
			return errors.New(".NET SDK 10 x64 not found")
		}
	}
	names := []string{}
	for _, p := range plans {
		action := "Cài mới"
		if p.previousFingerprint!="" {action="Cập nhật TEST (giữ bản sao lưu ngoài ApplicationPlugins)"}
		names = append(names, fmt.Sprintf("AutoCAD %d (%s) — %s\n%s", p.t.Year, p.tfm, action, p.dir))
	}
	mode := "Bộ cài sẽ biên dịch trên máy bằng SDK đã cài (NuGet có thể cần mạng)."
	if offline {
		mode = "Cài DLL đã biên dịch, không cần SDK hoặc mạng. Các phiên bản không có DLL sẽ bỏ qua."
	}
	if inspect { fmt.Fprintln(log,"\nKẾ HOẠCH CÀI:");fmt.Fprintln(log,strings.Join(names,"\n"));return nil }
	if msg("Cài bản TEST cho:\n"+strings.Join(names, "\n")+"\n\n"+mode+" Không thay đổi bảo mật CAD. Chưa nghiệm thu runtime.\nBấm Yes để tiếp tục.", 0x24) != 6 {
		return errors.New("Cancelled; nothing installed")
	}
	if e = os.MkdirAll(root, 0755); e != nil {
		return e
	}
	work, e := os.MkdirTemp(root, "HNL-Layout-staging-")
	if e != nil {
		return e
	}
	defer os.RemoveAll(work)
	src := filepath.Join(work, "src")
	if !offline {
		if e = os.Mkdir(src, 0755); e != nil {
			return e
		}
		fs, e := payload.ReadDir("payload")
		if e != nil {
			return e
		}
		for _, f := range fs {
			if f.IsDir() || f.Name() == "compatibility.csv" {
				continue
			}
			b, e := payload.ReadFile("payload/" + f.Name())
			if e != nil {
				return e
			}
			if e = os.WriteFile(filepath.Join(src, f.Name()), b, 0644); e != nil {
				return e
			}
		}
	}
	for i := range plans {
		p := &plans[i]
		p.stage = filepath.Join(work, fmt.Sprint(p.t.Year))
		dest := filepath.Dir(dllPath(p.stage))
		if e = os.MkdirAll(dest, 0755); e != nil {
			return e
		}
		if offline {
			entry := compiled[targetKey(p.t.Year, p.tfm)]
			bin, err := checkedDLL(payload, entry)
			if err != nil {
				return err
			}
			if err = os.WriteFile(dllPath(p.stage), bin, 0644); err != nil {
				return err
			}
		} else {
			fmt.Fprintf(log, "\nBuilding AutoCAD %d (%s)\n", p.t.Year, p.tfm)
			cmd := exec.Command(dotnet, "build", filepath.Join(src, "HnlLayout.csproj"), "-c", "Release", "-p:CadTargetFramework="+p.tfm, "-p:AcadDir="+p.dir, "-p:CadPlatform=x64", "-o", dest)
			cmd.Dir = src
			cmd.Stdout = log
			cmd.Stderr = log
			if e = cmd.Run(); e != nil {
				return fmt.Errorf("CAD %d build failed: %w; nothing installed", p.t.Year, e)
			}
		}
		dll := dllPath(p.stage)
		bin, e := os.ReadFile(dll)
		if e != nil {
			return e
		}
		pef, e := pe.Open(dll)
		if e != nil {
			return e
		}
		machine := pef.Machine
		pef.Close()
		if machine != pe.IMAGE_FILE_MACHINE_AMD64 {
			return errors.New("unexpected DLL architecture")
		}
		for _, n := range []string{"AcMgd.dll", "AcDbMgd.dll", "AcCoreMgd.dll"} {
			if exists(filepath.Join(dest, n)) {
				return errors.New("Autodesk DLL copy blocked")
			}
		}
		if e = os.WriteFile(filepath.Join(p.stage, "PackageContents.xml"), []byte(manifest(p.t)), 0644); e != nil {
			return e
		}
		if e = os.WriteFile(filepath.Join(p.stage, "BUILD_INFO.txt"), []byte(fmt.Sprintf("Build=PASS\nRuntime=PENDING\nYear=%d\nFramework=%s\nDLL_SHA256=%x\n", p.t.Year, p.tfm, sha256.Sum256(bin))), 0644); e != nil {
			return e
		}
	}
	if e = noCAD(); e != nil {
		return e
	}
	installed := []string{}
	for _, p := range plans {
		if e=noCAD();e!=nil{return fmt.Errorf("%w; installed: %v",e,installed)}
		m,err:=probeCAD(ts,cadCandidate{p.dir,"Recheck",p.t.Series})
		if err!=nil||m.Target.Year!=p.t.Year||m.Framework!=p.tfm {return fmt.Errorf("AutoCAD %d changed since preview; installed: %v",p.t.Year,installed)}
		backup := ""
		if p.previousFingerprint=="" {
			if _, e = os.Lstat(p.dest); !os.IsNotExist(e) {
				return fmt.Errorf("destination appeared: %s; installed: %v", p.dest, installed)
			}
		} else {
			current,err:=existingOwnedBundle(p.dest,p.t)
			if err!=nil||current!=p.previousFingerprint{return fmt.Errorf("Existing TEST bundle changed after confirmation: %s; installed: %v",p.dest,installed)}
			backupRoot:=filepath.Join(app,"HNL","LayoutManager","Backups")
			if err=os.MkdirAll(backupRoot,0755);err!=nil{return err}
			if st,err:=os.Lstat(backupRoot);err!=nil||!st.IsDir()||st.Mode()&os.ModeSymlink!=0{return fmt.Errorf("backup directory is not a regular directory")}
			container,err:=os.MkdirTemp(backupRoot,fmt.Sprintf("CAD%d-",p.t.Year));if err!=nil{return err}
			backup=filepath.Join(container,bundleName(p.t))
			if err=os.Rename(p.dest,backup);err!=nil{return fmt.Errorf("cannot back up prior LMP TEST bundle: %w",err)}
			fmt.Fprintln(log,"Previous TEST bundle backed up (outside ApplicationPlugins):",backup)
		}
		if e = os.Rename(p.stage, p.dest); e != nil {
			if backup!="" {
				if _,err:=os.Lstat(p.dest);os.IsNotExist(err) {
					if err=os.Rename(backup,p.dest);err!=nil{return fmt.Errorf("install failed; restore manually from retained backup %s: %w",backup,err)}
				}else{return fmt.Errorf("install failed; destination now occupied; retained backup %s: %w",backup,e)}
			}
			return fmt.Errorf("install %d failed: %w; installed: %v", p.t.Year, e, installed)
		}
		installed = append(installed, p.dest)
		fmt.Fprintln(log, "Installed:", p.dest)
	}

	return nil
}
func main() { os.Exit(entry()) }
func entry() int {
	options,err:=parseSetupOptions(os.Args[1:])
	if err!=nil {msg(err.Error(),0x10);return 1}
	if options.report!="" {
		self,e:=os.Executable();if e!=nil{return 2}
		name:=filepath.Base(options.report)
		if !strings.HasPrefix(name,"HNL-Layout-Plan-")||!strings.HasSuffix(name,".txt")||!sameDirectory(filepath.Dir(options.report),filepath.Dir(self)){return 2}
		f,e:=os.OpenFile(options.report,os.O_WRONLY|os.O_CREATE|os.O_EXCL,0600);if e!=nil{return 2}
		defer f.Close()
		if e=run(f,options,true);e!=nil {fmt.Fprintln(f,"\nCHƯA THỂ CÀI:",e);return 2}
		return 0
	}
	kernel.NewProc("SetConsoleOutputCP").Call(65001)
	dir, e := os.UserCacheDir()
	if e != nil {
		msg(e.Error(), 0x10)
		return 1
	}
	dir = filepath.Join(dir, "HNL", "LayoutManager", "Logs")
	if e = os.MkdirAll(dir, 0755); e != nil {
		msg(e.Error(), 0x10)
		return 1
	}
	f, e := os.CreateTemp(dir, "setup-*.log")
	if e != nil {
		msg(e.Error(), 0x10)
		return 1
	}
	defer f.Close()
	// GUI subsystem has no console; the file log must remain first and reliable.
	log := io.Writer(f)
	fmt.Fprintf(log, "HNL Layout Manager 2.2.3 packaging TEST | offline=%v\n", offline)
	if e = run(log,options,false); e != nil {
		fmt.Fprintln(log, e)
		msg("Chưa hoàn tất cài đặt:\n"+e.Error()+"\nLog: "+f.Name(), 0x10)
		return 1
	}
	msg("Đã chép bundle TEST. Mở AutoCAD, gõ LTO. Chưa kiểm thử Runtime; dùng DWG bản sao. Không nạp Lisp LTO cũ cùng lúc.\nLog: "+f.Name(), 0x40)

	return 0
}
