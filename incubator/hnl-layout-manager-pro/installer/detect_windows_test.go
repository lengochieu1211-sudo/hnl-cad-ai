//go:build windows && amd64
package main
import("fmt";"os/exec";"os";"path/filepath";"strings";"testing")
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
