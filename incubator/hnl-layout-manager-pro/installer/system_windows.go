//go:build windows && amd64
package main

import (
 "fmt"
 "io"
 "os"
 "path/filepath"
 "strings"
 "syscall"
 "time"
 "unsafe"
)

// Known Windows folders, not caller-controlled environment strings.
type winGUID struct {D1 uint32; D2,D3 uint16; D4 [8]byte}
var programFilesID=winGUID{0x905e63b6,0xc1bf,0x494e,[8]byte{0xb2,0x9c,0x65,0xb7,0x32,0xd3,0xd2,0x1a}}
var roamingID=winGUID{0x3eb685db,0x65f9,0x4cf6,[8]byte{0xa0,0x3a,0xe3,0xef,0x65,0x72,0x9f,0x3d}}
func systemDirectory()(string,error){
 b:=make([]uint16,32768)
 n,_,_:=kernel.NewProc("GetSystemDirectoryW").Call(uintptr(unsafe.Pointer(&b[0])),uintptr(len(b)))
 if n==0||n>=uintptr(len(b)){return "",fmt.Errorf("cannot determine Windows system directory")}
 p:=syscall.UTF16ToString(b)
 if !filepath.IsAbs(p){return "",fmt.Errorf("invalid Windows system directory")}
 return p,nil
}
func systemDLL(name string)string{p,e:=systemDirectory();if e!=nil{panic(e)};return filepath.Join(p,name)}
func adminToken()bool{r,_,_:=syscall.NewLazyDLL(systemDLL("shell32.dll")).NewProc("IsUserAnAdmin").Call();return r!=0}
func knownFolder(g winGUID)(string,error){
 var p *uint16
 ret,_,_:=syscall.NewLazyDLL(systemDLL("shell32.dll")).NewProc("SHGetKnownFolderPath").Call(uintptr(unsafe.Pointer(&g)),0,0,uintptr(unsafe.Pointer(&p)))
 if ret!=0||p==nil{return "",fmt.Errorf("Windows known folder unavailable (0x%x)",ret)}
 defer syscall.NewLazyDLL(systemDLL("ole32.dll")).NewProc("CoTaskMemFree").Call(uintptr(unsafe.Pointer(p)))
 path:=syscall.UTF16ToString(unsafe.Slice(p,32768))
 if !filepath.IsAbs(path)||len(filepath.VolumeName(path))!=2{return "",fmt.Errorf("not an absolute local Windows folder")}
 return filepath.Clean(path),nil
}
func rootFor(p string)string{return filepath.Join(p,"Autodesk","ApplicationPlugins")}
// Compare operating-system-authenticated user SIDs, not a profile filename,
// environment string or report produced in an elevated installer's temp directory.
// Same-account UAC has two tokens with the same user SID. Different-account
// ("over-the-shoulder") elevation and missing/contradictory identities fail closed.
func compareSessionIdentity(current,shell,wts string)error{
 if current==""||(shell==""&&wts==""){return fmt.Errorf("Không xác minh được tài khoản Windows đang đăng nhập. Mở bộ cài từ File Explorer bằng tài khoản hiện tại và cấp quyền UAC cho chính tài khoản đó. Chưa thay đổi dữ liệu.")}
 if (shell!=""&&!strings.EqualFold(shell,current))||(wts!=""&&!strings.EqualFold(wts,current)){return fmt.Errorf("Tài khoản Administrator khác tài khoản Windows đang đăng nhập. Không thể chuyển bundle TEST của người khác. Đăng nhập chính tài khoản có quyền admin hoặc liên hệ quản trị viên. Chưa thay đổi dữ liệu.")}
 return nil
}
func tokenSID(t syscall.Token)(string,error){
 u,e:=t.GetTokenUser();if e!=nil{return "",e}
 if u==nil||u.User.Sid==nil{return "",fmt.Errorf("missing Windows user SID")}
 return u.User.Sid.String()
}
func processSID(pid uint32)(string,error){
 h,e:=syscall.OpenProcess(0x1000,false,pid);if e!=nil{return "",e};defer syscall.CloseHandle(h)
 var t syscall.Token
 if e=syscall.OpenProcessToken(h,syscall.TOKEN_QUERY,&t);e!=nil{return "",e};defer t.Close()
 return tokenSID(t)
}
func processSession(pid uint32)(uint32,error){
 var session uint32
 n,_,e:=kernel.NewProc("ProcessIdToSessionId").Call(uintptr(pid),uintptr(unsafe.Pointer(&session)))
 if n==0{return 0,fmt.Errorf("cannot read Windows session: %v",e)}
 return session,nil
}
func interactiveShellSID(session uint32)(string,error){
 h,_,_:=user.NewProc("GetShellWindow").Call()
 if h==0{return "",fmt.Errorf("no desktop shell window")}
 var pid uint32
 n,_,_:=user.NewProc("GetWindowThreadProcessId").Call(h,uintptr(unsafe.Pointer(&pid)))
 if n==0||pid==0{return "",fmt.Errorf("no desktop shell process")}
 s,e:=processSession(pid);if e!=nil||s!=session{return "",fmt.Errorf("desktop shell is not in current Windows session")}
 return processSID(pid)
}
func wtsText(session,info uint32)(string,error){
 dll:=syscall.NewLazyDLL(systemDLL("wtsapi32.dll"))
 var p *uint16;var size uint32
 n,_,e:=dll.NewProc("WTSQuerySessionInformationW").Call(0,uintptr(session),uintptr(info),uintptr(unsafe.Pointer(&p)),uintptr(unsafe.Pointer(&size)))
 if n==0||p==nil{return "",fmt.Errorf("Windows session user unavailable: %v",e)}
 defer dll.NewProc("WTSFreeMemory").Call(uintptr(unsafe.Pointer(p)))
 if size<2||size>65536||size%2!=0{return "",fmt.Errorf("invalid Windows session user resource")}
 return syscall.UTF16ToString(unsafe.Slice(p,int(size/2))),nil
}
func interactiveWTSSID(session uint32)(string,error){
 name,e:=wtsText(session,5);if e!=nil||name==""{return "",fmt.Errorf("no Windows session username")}
 domain,e:=wtsText(session,7);if e!=nil||domain==""{return "",fmt.Errorf("no Windows session domain")}
 sid,_,kind,e:=syscall.LookupSID("",domain+"\\"+name)
 if e!=nil||kind!=1||sid==nil{return "",fmt.Errorf("cannot resolve Windows session account SID")}
 return sid.String()
}
func currentSessionIdentity()(current,shell,wts string,e error){
 t,e:=syscall.OpenCurrentProcessToken();if e!=nil{return "","","",e};defer t.Close()
 current,e=tokenSID(t);if e!=nil{return "","","",e}
 session,e:=processSession(uint32(os.Getpid()));if e!=nil||session==0{return current,"","",fmt.Errorf("interactive Windows session unavailable")}
 // Do not let an unavailable domain controller indefinitely block setup.
 // The shell token is authoritative independently, and a returned contradictory
 // session SID must never be overridden.
 shell,_=interactiveShellSID(session)
 ch:=make(chan string,1)
 go func(){sid,_:=interactiveWTSSID(session);ch<-sid}()
 select{case wts=<-ch:case <-time.After(3*time.Second):}
 return current,shell,wts,nil
}
func verifiedInteractiveProfile(log io.Writer)(string,error){
 current,shell,wts,e:=currentSessionIdentity()
 if e!=nil{return "",fmt.Errorf("Không xác minh được phiên Windows đang đăng nhập. Chưa thay đổi dữ liệu. (%v)",e)}
 if e=compareSessionIdentity(current,shell,wts);e!=nil{return "",e}
 app,e:=knownFolder(roamingID);if e!=nil{return "",e}
 if e=safeChain(app);e!=nil{return "",e}
 fmt.Fprintf(log,"Verified same Windows account by OS SID (desktop=%v, WTS=%v); no temporary original-profile report.\n",shell!="",wts!="")
 return app,nil
}
// Reject junction/reparse points from volume to leaf, including missing suffix.
func safeChain(p string)error{
 for d:=filepath.Clean(p);;d=filepath.Dir(d){
  attr,e:=syscall.GetFileAttributes(ptr(d))
  if e==nil && attr&0x400!=0{return fmt.Errorf("reparse point not allowed: %s",d)}
  if e!=nil && e!=syscall.ERROR_FILE_NOT_FOUND && e!=syscall.ERROR_PATH_NOT_FOUND{return e}
  if filepath.Dir(d)==d{break}
 }
 return nil
}
func checkBundlePath(p string)error{return safeChain(p)}
func existsBundle(p string)(bool,error){
 if e:=safeChain(p);e!=nil{return false,e}
 _,e:=os.Lstat(p)
 if os.IsNotExist(e){return false,nil}
 return e==nil,e
}
func backupBundle(p,root string,t Target,expected string,legacy bool,log io.Writer)(string,error){
 if e:=safeChain(p);e!=nil{return "",e}
 var actual string;var e error
 if legacy{actual,e=legacyOwnedBundle(p,t)}else{actual,e=existingOwnedBundle(p,t)}
 if e!=nil||actual!=expected{return "",fmt.Errorf("owned bundle changed after confirmation: %s",p)}
 if e=safeChain(root);e!=nil{return "",e}
 if e=os.MkdirAll(root,0755);e!=nil{return "",e}
 if e=safeChain(root);e!=nil{return "",e}
 folder,e:=os.MkdirTemp(root,fmt.Sprintf("CAD%d-",t.Year));if e!=nil{return "",e}
 dst:=filepath.Join(folder,bundleName(t))
 if e=os.Rename(p,dst);e!=nil{return "",fmt.Errorf("backup failed, original left in place: %w",e)}
 fmt.Fprintln(log,"Owned LMP bundle backed up:",dst)
 return dst,nil
}
func restoreBundle(backup,p string)error{
 if backup==""{return nil}
 if e:=safeChain(backup);e!=nil{return e}
 if e:=safeChain(p);e!=nil{return e}
 if _,e:=os.Lstat(p);!os.IsNotExist(e){return fmt.Errorf("restore destination occupied, retained backup %s",backup)}
 return os.Rename(backup,p)
}
// Uninstall only owned system bundles. Move to protected recovery location rather than
// recursively deleting data; Inno removes its own helper and registration afterward.
func uninstallSystem(log io.Writer)error{
 if !adminToken(){return fmt.Errorf("Administrator token required")}
 if e:=noCAD();e!=nil{return e}
 pf,e:=knownFolder(programFilesID);if e!=nil{return e}
 root:=rootFor(pf)
 b,e:=payload.ReadFile("payload/compatibility.csv");if e!=nil{return e}
 ts,e:=targets(strings.NewReader(string(b)));if e!=nil{return e}
 type plan struct{t Target;p,fp,bak string}
 rows:=[]plan{}
 for _,t:=range ts{
  p:=filepath.Join(root,bundleName(t))
  yes,e:=existsBundle(p);if e!=nil{return e};if !yes{continue}
  fp,e:=existingOwnedBundle(p,t);if e!=nil{return fmt.Errorf("unrecognized LMP system bundle; uninstall stopped without deleting data: %s: %w",p,e)}
  rows=append(rows,plan{t:t,p:p,fp:fp})
 }
 for i:=range rows{
  if e=noCAD();e==nil{rows[i].bak,e=backupBundle(rows[i].p,filepath.Join(pf,"HNL Tool","LayoutManagerBackups"),rows[i].t,rows[i].fp,false,log)}
  if e!=nil{for j:=i-1;j>=0;j--{if err:=restoreBundle(rows[j].bak,rows[j].p);err!=nil{fmt.Fprintln(log,"Retained backup:",rows[j].bak,err)}};return e}
 }
 return nil
}
