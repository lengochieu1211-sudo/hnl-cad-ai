package main

import ("os";"strings";"testing")

func TestModernJsonIsolationR107(t *testing.T){
 for _,path:=range []string{"Palette.cs","native/Hnl.CadMcp.Palette.csproj","scripts/build-professional-installer.ps1","scripts/stage_installer.py","palette_install_windows.go"}{
  b,e:=os.ReadFile(path);if e!=nil{t.Fatal(e)}
  if strings.Contains(string(b),"ModernWireR107"){t.Fatal("test-only candidate leaked into live path",path)}
 }
 b,e:=os.ReadFile("Palette.cs");if e!=nil{t.Fatal(e)}
 for _,term:=range []string{"new JavaScriptSerializer{MaxJsonLength=MaxChars,RecursionLimit=64}.Deserialize<Dictionary<string,object>>(raw)","NativePlanPreflight.Validate(data)","RevisionMatches(current)"}{
  if !strings.Contains(string(b),term){t.Fatal("live guard changed",term)}
 }
}
