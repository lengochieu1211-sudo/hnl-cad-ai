package main

import (
 "bytes"
 "encoding/json"
 "os"
 "strings"
 "testing"
)

func TestModernRequestIsolationR108(t *testing.T){
 for _,path:=range []string{"Palette.cs","native/Hnl.CadMcp.Palette.csproj","scripts/build-professional-installer.ps1","scripts/stage_installer.py","palette_install_windows.go"}{
  b,e:=os.ReadFile(path);if e!=nil{t.Fatal(e)}
  if strings.Contains(string(b),"ModernRequestR108"){t.Fatal("isolated fixture in live path",path)}
 }
 b,e:=os.ReadFile("palette.go");if e!=nil{t.Fatal(e)}
 for _,term:=range []string{"1500001","1500000","65536","json.Unmarshal(raw, &in)"}{
  if !strings.Contains(string(b),term){t.Fatal("review wire ceiling/decoder",term)}
 }
}

// Run only with the explicit synthetic request emitted by the isolated C# fixture.
// No installed engine, subprocess launch, external AI or user data.
func TestModernRequestInteropR108(t *testing.T){
 path:=os.Getenv("HNL_R108_SYNTHETIC_REQUEST")
 if path==""{t.Skip("requires exact synthetic C# fixture output")}
 b,e:=os.ReadFile(path);if e!=nil{t.Fatal(e)}
 var req struct{Action,Provider,Model,Key,Prompt string;Units int}
 if len(b)>65536||json.Unmarshal(b,&req)!=nil||req.Action!="plan"||req.Provider!="Demo"||req.Model!=""||req.Key!=""||req.Prompt!="Vẽ trần thạch cao 🏠"||req.Units!=4{t.Fatal("synthetic wire mismatch")}
 var out bytes.Buffer
 if e=paletteCLI(bytes.NewReader(b),&out);e!=nil{t.Fatal(e)}
 var result M
 if json.Unmarshal(out.Bytes(),&result)!=nil||result["ok"]!=true||result["version"]!=version{t.Fatal("offline demo decode failed")}
 plan,ok:=result["result"].(map[string]any);if !ok{t.Fatal("missing demo plan")}
 shapes,ok:=plan["shapes"].([]any);if !ok||len(shapes)!=2{t.Fatal("demo geometry changed")}
}
