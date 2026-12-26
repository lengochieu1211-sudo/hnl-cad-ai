//go:build windows && amd64
package main
import("crypto/sha256";"io";"fmt";"os/exec";"os";"path/filepath";"strings";"testing")
func TestActualWindowsIdentityRejectsNonAutodeskExe(t *testing.T){
 dir:=t.TempDir()
 self,e:=os.Executable();if e!=nil{t.Fatal(e)}
 b,e:=os.ReadFile(self);if e!=nil{t.Fatal(e)}
 fake:=filepath.Join(dir,"acad.exe")
 if e=os.WriteFile(fake,b,0644);e!=nil{t.Fatal(e)}
 if _,e=expandCADPath(fake);e!=nil{t.Fatalf("local executable path rejected: %v",e)}
 if _,e=expandCADPath(dir);e!=nil{t.Fatalf("local folder path rejected: %v",e)}
 if _,e=expandCADPath(`\\server\share\acad.exe`);e==nil{t.Fatal("network path accepted")}
 if _,e=expandCADPath("acad.exe");e==nil{t.Fatal("relative path accepted")}
 _,e=probeCAD([]Target{{2023,"R24.2","net48",""}},cadCandidate{fake,"Manual Browse",""})
 if e==nil||(!strings.Contains(e.Error(),"identity")&&!strings.Contains(e.Error(),"Autodesk")){t.Fatalf("non-Autodesk PE did not fail identity gate: %v",e)}
}

func TestActualWindowsReproducesObservedExecutableVersions(t *testing.T){
 csc:=filepath.Join(os.Getenv("SystemRoot"),"Microsoft.NET","Framework64","v4.0.30319","csc.exe")
 if _,e:=os.Stat(csc);e!=nil{t.Fatalf("fixture C# compiler unavailable: %v",e)}
 targets:=[]Target{{2023,"R24.2","net48",""},{2027,"R26.0","net10.0-windows",""}}
 for _,tc:=range []struct{year int;build,api string}{
  {2023,"30.2.0.0","24.2.0.0"},{2027,"32.0.0.0","26.0.0.0"},
 }{
  t.Run(fmt.Sprint(tc.year),func(t *testing.T){
   dir:=t.TempDir()
   compile:=func(name,kind,version,body string){
    src:=filepath.Join(dir,name+".cs")
    code:="using System.Reflection; [assembly: AssemblyVersion(\""+version+"\")] [assembly: AssemblyFileVersion(\""+version+"\")] [assembly: AssemblyCompany(\"Autodesk fixture\")] [assembly: AssemblyProduct(\"AutoCAD fixture\")] "+body
    if e:=os.WriteFile(src,[]byte(code),0600);e!=nil{t.Fatal(e)}
    out:=filepath.Join(dir,name)
    cmd:=exec.Command(csc,"/nologo","/platform:x64","/target:"+kind,"/out:"+out,src)
    if b,e:=cmd.CombinedOutput();e!=nil{t.Fatalf("compile fixture: %v %s",e,b)}
   }
   compile("acad.exe","exe",tc.build,"public class Fixture { public static void Main() {} }")
   for _,name:=range sdkDLLNames{compile(name+".dll","library",tc.api,"public class SimulatedCadMetadata {}")}
   a,b,e:=fileVersion(filepath.Join(dir,"acad.exe"))
   if e!=nil{t.Fatal(e)}
   for _,target:=range targets{if seriesMatches(target,a,b){t.Fatal("fixture did not reproduce unsupported acad.exe version")}}
   hint:="";for _,target:=range targets{if target.Year==tc.year{hint=target.Series}}
   for _,c:=range []cadCandidate{{dir,"Registry HKLM64 AcadLocation",hint},{filepath.Join(dir,"acad.exe"),"Manual Browse",""}}{
    m,e:=probeCAD(targets,c);if e!=nil||m.Target.Year!=tc.year{t.Fatalf("real Windows metadata path failed: %v %v",m,e)}
   }
   if _,e:=probeCAD(targets,cadCandidate{dir,"Registry HKLM64 AcadLocation","R25.1"});e==nil{t.Fatal("contradictory registry accepted")}
  })
 }
}

func TestSystemBundleMigrationAndRollbackFixture(t *testing.T){
 target:=Target{2023,"R24.2","net48",""}
 tmp:=t.TempDir()
 src:=filepath.Join(tmp,"Autodesk","ApplicationPlugins",bundleName(target))
 backupRoot:=filepath.Join(tmp,"HNL","Backups")
 if e:=os.MkdirAll(filepath.Dir(dllPath(src)),0755);e!=nil{t.Fatal(e)}
 blob:=[]byte("fixture migration only")
 hash:=fmt.Sprintf("%x",sha256.Sum256(blob))
 key:=fmt.Sprintf("2023/net48/%s",hash)
 priorLegacySHA[key]=true;defer delete(priorLegacySHA,key)
 if e:=os.WriteFile(dllPath(src),blob,0644);e!=nil{t.Fatal(e)}
 if e:=os.WriteFile(filepath.Join(src,"PackageContents.xml"),[]byte(legacyManifest(target)),0644);e!=nil{t.Fatal(e)}
 info:="Build=PASS\nRuntime=PENDING\nYear=2023\nFramework=net48\nDLL_SHA256="+hash+"\n"
 if e:=os.WriteFile(filepath.Join(src,"BUILD_INFO.txt"),[]byte(info),0644);e!=nil{t.Fatal(e)}
 fp,e:=legacyOwnedBundle(src,target);if e!=nil{t.Fatal(e)}
 if _,e=existingOwnedBundle(src,target);e==nil{t.Fatal("legacy treated as system owned")}
 p,e:=backupBundle(src,backupRoot,target,fp,true,io.Discard);if e!=nil{t.Fatal(e)}
 if _,e=os.Stat(src);!os.IsNotExist(e){t.Fatal("duplicate legacy left")}
 if e=restoreBundle(p,src);e!=nil{t.Fatal(e)}
 if _,e=legacyOwnedBundle(src,target);e!=nil{t.Fatal(e)}
 if e=os.WriteFile(filepath.Join(src,"unknown.dwg"),[]byte("preserve"),0644);e!=nil{t.Fatal(e)}
 if _,e=backupBundle(src,backupRoot,target,fp,true,io.Discard);e==nil{t.Fatal("unknown file moved")}
 if _,e=os.Stat(filepath.Join(src,"unknown.dwg"));e!=nil{t.Fatal("unrelated data disappeared")}
}

func TestSameSessionIdentityFailClosed(t *testing.T){
 a,b:="S-1-5-21-1-2-3-1001","S-1-5-21-1-2-3-1002"
 cases:=[]struct{current,shell,wts string;ok bool}{
  {a,a,a,true},{a,a,"",true},{a,"",a,true},{a,b,a,false},{a,a,b,false},{a,b,b,false},{a,"","",false},{"",a,a,false},
 }
 for _,x:=range cases{e:=compareSessionIdentity(x.current,x.shell,x.wts);if (e==nil)!=x.ok{t.Fatalf("identity comparison mismatch: %v %v",x,e)}}
}
func TestNativeInteractiveProfileEvidence(t *testing.T){
 current,shell,wts,e:=currentSessionIdentity()
 t.Logf("Real Windows session: current=%v, shell=%v, WTS=%v, session error=%v",current!="",shell!="",wts!="",e)
 if current==""{t.Fatal("Windows process user SID unavailable")}
 app,err:=verifiedInteractiveProfile(io.Discard)
 if e==nil&&compareSessionIdentity(current,shell,wts)==nil{
  if err!=nil||!filepath.IsAbs(app){t.Fatalf("Verified Windows profile rejected: %v",err)}
  t.Log("Verified interactive Windows profile with operating-system SIDs; no original-user temp file")
 }else{
  if err==nil{t.Fatal("Missing/different interactive identity accepted")}
  t.Log("Fail-closed on unavailable or different Windows identity, no migration")
 }
}
