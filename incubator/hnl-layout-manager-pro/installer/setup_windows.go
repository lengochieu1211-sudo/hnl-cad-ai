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
var version = syscall.NewLazyDLL(systemDLL("version.dll"))
var user = syscall.NewLazyDLL(systemDLL("user32.dll"))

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
	sys,e:=systemDirectory();if e!=nil{return e}
	cmd := exec.Command(filepath.Join(sys,"tasklist.exe"), "/FI", "IMAGENAME eq acad.exe", "/FO", "CSV", "/NH")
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
 legacy,legacyFingerprint,systemBackup,legacyBackup,newFingerprint string
 installed bool
}

func run(log io.Writer, options setupOptions, inspect bool) (err error) {
 if !adminToken(){return fmt.Errorf("Administrator token required; start native Setup")}
	if e := noCAD(); e != nil {
		return e
	}
 pf,e:=knownFolder(programFilesID);if e!=nil{return e}
 if !offline{return fmt.Errorf("System installation requires verified offline precompiled payload; no elevated build.")}
 if e=safeChain(filepath.Join(pf,"HNL Tool","Layout Manager Pro TEST"));e!=nil{return e}
 app,e:=sameProfile(options.originalProfile);if e!=nil{return e}
	raw, e := payload.ReadFile("payload/compatibility.csv")
	if e != nil {
		return e
	}
	ts, e := targets(bytes.NewReader(raw))
	if e != nil {
		return e
	}
 root:=rootFor(pf);legacyRoot:=rootFor(app)
 for _,r:=range []string{root,legacyRoot}{
  if e=safeChain(r);e!=nil{return e}
  p:=filepath.Join(r,"HNL.LayoutManager.bundle")
  yes,e:=existsBundle(p);if e!=nil{return e}
  if yes{return fmt.Errorf("Previous generic HNL Layout bundle exists: %s. No data changed. Review manually; do not remove HCF/HCE/AI CAD.",p)}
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
		if yes,err:=existsBundle(dest);err!=nil{return err}else if yes {
			previous, e = existingOwnedBundle(dest,t)
			if e != nil {
				skipped = append(skipped,fmt.Sprintf("AutoCAD %d: bundle TEST hiện có không xác minh được (%v). Không ghi đè.",t.Year,e))
				continue
			}
		}
		legacy:=filepath.Join(legacyRoot,bundleName(t))
  legacyFP:=""
  if yes,err:=existsBundle(legacy);err!=nil{return err}else if yes{
   legacyFP,e=legacyOwnedBundle(legacy,t)
   if e!=nil{return fmt.Errorf("Unrecognized existing per-user LMP TEST: %s (%v). No data changed; review before cài.",legacy,e)}
  }
  plans = append(plans, installTarget{t:t,dir:dir,tfm:tfm,dest:dest,previousFingerprint:previous,legacy:legacy,legacyFingerprint:legacyFP})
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
		if p.legacyFingerprint!=""{action+="; sao lưu và chuyển TEST cũ từ AppData ra ngoài ApplicationPlugins"}
  names = append(names, fmt.Sprintf("AutoCAD %d (%s) — %s\n%s\nĐích: %s",p.t.Year,p.tfm,action,p.dir,p.dest))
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
 if e=safeChain(root);e!=nil{return e}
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
		if e = os.WriteFile(filepath.Join(p.stage, "BUILD_INFO.txt"), []byte(fmt.Sprintf("Owner=%s\nBuild=PASS\nRuntime=PENDING\nYear=%d\nFramework=%s\nDLL_SHA256=%x\n",systemOwner,p.t.Year,p.tfm,sha256.Sum256(bin))), 0644); e != nil {
			return e
		}
	}
	if e = noCAD(); e != nil {
		return e
	}
 systemBackupRoot:=filepath.Join(pf,"HNL Tool","LayoutManagerBackups")
 legacyBackupRoot:=filepath.Join(app,"HNL","LayoutManager","Backups")
 // Roll back any prior completed plan on failure; retain backups if a changed
 // destination cannot be safely restored, never remove an unknown directory.
 defer func(){
  if err==nil{return}
  for i:=len(plans)-1;i>=0;i--{
   p:=&plans[i]
   if p.installed{if _,e:=backupBundle(p.dest,systemBackupRoot,p.t,p.newFingerprint,false,log);e!=nil{fmt.Fprintln(log,"Rollback retained newly installed bundle:",p.dest,e)}}
   if e:=restoreBundle(p.systemBackup,p.dest);e!=nil{fmt.Fprintln(log,"Retained system backup:",p.systemBackup,e)}
   if e:=restoreBundle(p.legacyBackup,p.legacy);e!=nil{fmt.Fprintln(log,"Retained per-user backup:",p.legacyBackup,e)}
  }
 }()
 for i:=range plans{
  p:=&plans[i]
  if e=noCAD();e!=nil{return e}
  m,e:=probeCAD(ts,cadCandidate{p.dir,"Recheck",p.t.Series})
  if e!=nil||m.Target.Year!=p.t.Year||m.Framework!=p.tfm{return fmt.Errorf("AutoCAD %d changed since preview",p.t.Year)}
  if e=safeChain(p.dest);e!=nil{return e}
  p.newFingerprint,e=existingOwnedBundle(p.stage,p.t);if e!=nil{return e}
  if p.legacyFingerprint!=""{
   p.legacyBackup,e=backupBundle(p.legacy,legacyBackupRoot,p.t,p.legacyFingerprint,true,log);if e!=nil{return e}
  }else if yes,err:=existsBundle(p.legacy);err!=nil{return err}else if yes{return fmt.Errorf("Legacy per-user LMP bundle appeared after confirmation")}
  if p.previousFingerprint!=""{
   p.systemBackup,e=backupBundle(p.dest,systemBackupRoot,p.t,p.previousFingerprint,false,log);if e!=nil{return e}
  }else if yes,err:=existsBundle(p.dest);err!=nil{return err}else if yes{return fmt.Errorf("destination appeared: %s",p.dest)}
  if e=os.Rename(p.stage,p.dest);e!=nil{return e}
  p.installed=true
  fmt.Fprintln(log,"Installed:",p.dest)
 }

	return nil
}
func main() { os.Exit(entry()) }
func entry() int {
 if len(os.Args)==3&&os.Args[1]=="--report-profile"{
  self,e:=os.Executable();if e!=nil{return 2}
  path:=os.Args[2]
  if filepath.Base(path)!="HNL-Layout-OriginalProfile.txt"||!sameDirectory(filepath.Dir(path),filepath.Dir(self)){return 2}
  app,e:=knownFolder(roamingID);if e!=nil{return 2}
  f,e:=os.OpenFile(path,os.O_WRONLY|os.O_CREATE|os.O_EXCL,0600);if e!=nil{return 2};defer f.Close()
  if _,e=fmt.Fprintln(f,"\uFEFF"+app);e!=nil{return 2};return 0
 }
 if len(os.Args)==2&&os.Args[1]=="--uninstall"{
  pf,e:=knownFolder(programFilesID);if e!=nil{return 2}
  self,e:=os.Executable();if e!=nil||!sameDirectory(filepath.Dir(self),filepath.Join(pf,"HNL Tool","Layout Manager Pro TEST")){return 2}
  if msg("Gỡ các bundle LMP TEST đã xác minh khỏi Program Files? Giữ bản sao lưu và dữ liệu bản vẽ.",0x24)!=6{return 2}
  if e=uninstallSystem(io.Discard);e!=nil{msg("Không gỡ LMP: "+e.Error(),0x10);return 2};return 0
 }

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
 if e=safeChain(dir);e!=nil{msg(e.Error(),0x10);return 1}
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
	msg("Đã chép bundle TEST. Mở AutoCAD, gõ LTO hoặc LMP. Chưa kiểm thử Runtime; dùng DWG bản sao. Không nạp Lisp LTO cũ cùng lúc.\nLog: "+f.Name(), 0x40)

	return 0
}
