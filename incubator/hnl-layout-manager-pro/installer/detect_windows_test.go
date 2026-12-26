//go:build windows && amd64
package main
import("os";"path/filepath";"strings";"testing")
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
