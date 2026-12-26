//go:build windows && amd64

package main

import (
 "context"
 "debug/pe"
 "os/exec"
 "time"
 "encoding/json"
 "fmt"
 "io"
 "os"
 "path/filepath"
 "runtime"
 "strings"
 "syscall"
 "unsafe"
)

func expandCADPath(s string) (string,error) {
 s=strings.TrimSpace(strings.Trim(s,"\""))
 if strings.ContainsAny(s,"\r\n\x00\"") {return "",fmt.Errorf("invalid path")}
 if strings.Contains(s,"%") {
  b:=make([]uint16,32768)
  n,_,_:=kernel.NewProc("ExpandEnvironmentStringsW").Call(uintptr(unsafe.Pointer(ptr(s))),uintptr(unsafe.Pointer(&b[0])),uintptr(len(b)))
  if n==0||n>uintptr(len(b)){return "",fmt.Errorf("cannot expand registry path")}
  s=syscall.UTF16ToString(b)
 }
 if !filepath.IsAbs(s)||len(filepath.VolumeName(s))!=2||filepath.VolumeName(s)[1]!=':' {return "",fmt.Errorf("select a local drive absolute path")}
 s=filepath.Clean(s)
 if strings.EqualFold(filepath.Base(s),"acad.exe"){s=filepath.Dir(s)}
 dir,e:=filepath.EvalSymlinks(s);if e!=nil{return "",e}
 if !filepath.IsAbs(dir)||len(filepath.VolumeName(dir))!=2||filepath.VolumeName(dir)[1]!=':' {return "",fmt.Errorf("resolved path is not a local drive")}
 return dir,nil
}

// Version strings are read from the executable resources; no Autodesk executable
// or DLL is ever loaded or launched as part of detection.
func acadIdentity(p string) (bool,error) {
 var h uint32
 n,_,_:=version.NewProc("GetFileVersionInfoSizeW").Call(uintptr(unsafe.Pointer(ptr(p))),uintptr(unsafe.Pointer(&h)))
 if n==0||n>16*1024*1024{return false,fmt.Errorf("cannot read acad.exe version identity")}
 b:=make([]byte,n)
 ok,_,_:=version.NewProc("GetFileVersionInfoW").Call(uintptr(unsafe.Pointer(ptr(p))),0,n,uintptr(unsafe.Pointer(&b[0])))
 if ok==0{return false,fmt.Errorf("cannot read acad.exe product resource")}
 query:=func(key string)(unsafe.Pointer,uint32){
  var data unsafe.Pointer;var length uint32
  r,_,_:=version.NewProc("VerQueryValueW").Call(uintptr(unsafe.Pointer(&b[0])),uintptr(unsafe.Pointer(ptr(key))),uintptr(unsafe.Pointer(&data)),uintptr(unsafe.Pointer(&length)))
  if r==0{return nil,0};return data,length
 }
 ids:=[]string{"040904b0","040904e4"}
 data,l:=query(`\VarFileInfo\Translation`)
 if data!=nil && l>=4 && l<=4096{
  words:=unsafe.Slice((*uint16)(data),int(l)/2)
  for i:=0;i+1<len(words);i+=2{ids=append(ids,fmt.Sprintf("%04x%04x",words[i],words[i+1]))}
 }
 result:=false
 for _,id:=range ids{
  get:=func(key string)string{
   ptr,n:=query(`\StringFileInfo\`+id+`\`+key)
   if ptr==nil||n==0||n>8192{return ""}
   return strings.ToLower(syscall.UTF16ToString(unsafe.Slice((*uint16)(ptr),int(n))))
  }
  company,product,original:=get("CompanyName"),get("ProductName"),get("OriginalFilename")
  if strings.Contains(company,"autodesk") && !strings.Contains(product,"autocad lt") &&
   (strings.EqualFold(original,"acad.exe")||strings.Contains(product,"autocad")){result=true;break}
 }
 runtime.KeepAlive(b)
 if !result{return false,fmt.Errorf("acad.exe is not identified as Autodesk AutoCAD (not LT)")}
 return true,nil
}

func probeCAD(ts []Target,c cadCandidate)(cadMatch,error){
 dir,e:=expandCADPath(c.Path);if e!=nil{return cadMatch{},e}
 exe:=filepath.Join(dir,"acad.exe")
 f,e:=pe.Open(exe);if e!=nil{return cadMatch{},fmt.Errorf("invalid or missing acad.exe: %w",e)}
 machine,characteristics:=f.Machine,f.Characteristics; f.Close()
 if machine!=pe.IMAGE_FILE_MACHINE_AMD64||characteristics&pe.IMAGE_FILE_DLL!=0{return cadMatch{},fmt.Errorf("acad.exe must be x64 executable")}
 if _,e=acadIdentity(exe);e!=nil{return cadMatch{},e}
 // acad.exe FileVersion is an internal build number, not the API series.
 // Real AutoCAD 2023/2027 installations report 30.2 / 32.0 here.
 for _,name:=range sdkDLLNames {
  dll:=filepath.Join(dir,name+".dll");d,err:=pe.Open(dll)
  if err!=nil{return cadMatch{},fmt.Errorf("missing/invalid %s.dll: %w",name,err)}
  isDLL:=d.Characteristics&pe.IMAGE_FILE_DLL!=0
  var clr bool
  switch h:=d.OptionalHeader.(type) {
  case *pe.OptionalHeader64: clr=h.NumberOfRvaAndSizes>=15&&h.DataDirectory[14].VirtualAddress!=0&&h.DataDirectory[14].Size>=72
  case *pe.OptionalHeader32: clr=d.Machine==pe.IMAGE_FILE_MACHINE_I386&&h.NumberOfRvaAndSizes>=15&&h.DataDirectory[14].VirtualAddress!=0&&h.DataDirectory[14].Size>=72
  }
  d.Close()
  if !isDLL||!clr{return cadMatch{},fmt.Errorf("%s.dll is not a managed PE DLL",name)}
 }
 ids,e:=readManagedIdentities(dir)
 if e!=nil{return cadMatch{},e}
 target,e:=targetFromManagedIdentities(ts,c.SeriesHint,ids)
 if e!=nil{return cadMatch{},e}
 var data []byte
 if target.Updated!="" {
  f,e:=os.Open(filepath.Join(dir,"acad.runtimeconfig.json"));if e!=nil{return cadMatch{},e}
  data,e=io.ReadAll(io.LimitReader(f,1048577));f.Close()
  if e!=nil||len(data)>1048576{return cadMatch{},fmt.Errorf("invalid runtimeconfig size")}
 }
 tfm,e:=framework(target,data);if e!=nil{return cadMatch{},e}
 return cadMatch{target,dir,tfm,c.Source},nil
}

// Use the Windows system .NET metadata-only API. It opens/closes the assembly
// manifest without loading the Autodesk DLL into any application domain.
// Paths are environment data, not interpolated into PowerShell commands.
func readManagedIdentities(dir string)([]sdkIdentity,error) {
 sys:=os.Getenv("SystemRoot")
 if !filepath.IsAbs(sys){return nil,fmt.Errorf("SystemRoot unavailable")}
 ps:=filepath.Join(sys,"System32","WindowsPowerShell","v1.0","powershell.exe")
 const script=`$ErrorActionPreference='Stop'; $files=@('AcMgd','AcDbMgd','AcCoreMgd'); $rows=@(foreach($name in $files){ $a=[Reflection.AssemblyName]::GetAssemblyName([IO.Path]::Combine($env:HNL_METADATA_DIR,$name+'.dll')); [PSCustomObject]@{Name=$a.Name; Major=$a.Version.Major; Minor=$a.Version.Minor} }); ConvertTo-Json -Compress -InputObject $rows`
 ctx,cancel:=context.WithTimeout(context.Background(),20*time.Second);defer cancel()
 cmd:=exec.CommandContext(ctx,ps,"-NoLogo","-NoProfile","-NonInteractive","-Command",script)
 cmd.SysProcAttr=&syscall.SysProcAttr{HideWindow:true,CreationFlags:0x08000000}
 env:=[]string{}
 for _,v:=range os.Environ(){if !strings.HasPrefix(strings.ToUpper(v),"HNL_METADATA_DIR="){env=append(env,v)}}
 cmd.Env=append(env,"HNL_METADATA_DIR="+dir)
 out,err:=cmd.Output()
 if err!=nil{return nil,fmt.Errorf("cannot read managed SDK metadata: %w",err)}
 if len(out)>8192{return nil,fmt.Errorf("invalid SDK metadata size")}
 var ids []sdkIdentity
 if e:=json.Unmarshal(out,&ids);e!=nil{return nil,fmt.Errorf("invalid SDK metadata: %w",e)}
 return ids,nil
}

func sameDirectory(a,b string)bool {
 u,e:=os.Stat(a);if e!=nil||!u.IsDir(){return false}
 v,e:=os.Stat(b);return e==nil&&v.IsDir()&&os.SameFile(u,v)
}
func readSetupCandidates(path string)([]cadCandidate,error){
 if path==""{return nil,nil}
 self,e:=os.Executable();if e!=nil{return nil,e}
 if !strings.EqualFold(filepath.Base(path),"HNL-Layout-Candidates.txt")||!sameDirectory(filepath.Dir(path),filepath.Dir(self)){return nil,fmt.Errorf("candidate file is outside the private installer directory")}
 f,e:=os.Open(path);if e!=nil{return nil,e};defer f.Close()
 st,e:=f.Stat();if e!=nil||st.Size()>65536{return nil,fmt.Errorf("candidate file unavailable or too large")}
 return parseRegistryCandidates(f)
}

func discoverCAD(ts []Target,log io.Writer,manual,candidateFile string)([]cadMatch,error){
 candidates,e:=readSetupCandidates(candidateFile);if e!=nil{return nil,e}
 // Standard roots stay as fallback. ProgramW6432 matters when a launcher is 32-bit.
 for _,key:=range []string{"ProgramFiles","ProgramW6432"}{
  pf:=os.Getenv(key);if !filepath.IsAbs(pf){continue}
  for _,t:=range ts{dir:=filepath.Join(pf,"Autodesk",fmt.Sprintf("AutoCAD %d",t.Year))
   if exists(filepath.Join(dir,"acad.exe")){candidates=append(candidates,cadCandidate{dir,"Standard "+key,t.Series})}
  }
 }
 matches,notes:=selectCAD(candidates,manual,func(c cadCandidate)(cadMatch,error){
  m,e:=probeCAD(ts,c)
  if e!=nil{fmt.Fprintf(log,"Rejected: %s | %s | %v\n",c.Source,c.Path,e)}
  return m,e
 })
 for _,n:=range notes{fmt.Fprintln(log,n)}
 for _,m:=range matches{fmt.Fprintf(log,"Detected: AutoCAD %d (%s) | %s | %s\n",m.Target.Year,m.Framework,m.Dir,m.Source)}
 if len(matches)==0 {
  reason:="Không tìm thấy AutoCAD hợp lệ.\nQuay lại bước Chọn AutoCAD, bấm Browse chọn acad.exe hoặc nhập thư mục AutoCAD."
  if len(notes)>0{reason+="\n"+notes[0]}
  return nil,fmt.Errorf("%s",reason)
 }
 return matches,nil
}
