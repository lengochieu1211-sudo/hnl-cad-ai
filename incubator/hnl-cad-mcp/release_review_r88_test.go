package main

import (
 "encoding/json"
 "encoding/xml"
 "os"
 "strings"
 "testing"
)

func TestReleaseReviewR88(t *testing.T) {
 t.Run("incident marker retained",func(t *testing.T){
  b,e:=os.ReadFile("SECURITY_RELEASE_HOLD.json");if e!=nil{t.Fatal(e)}
  var hold struct{Status string;Incident string;AffectedHead string `json:"affected_head"`;Conditions []string `json:"release_conditions"`}
  if e=json.Unmarshal(b,&hold);e!=nil{t.Fatal(e)}
  if hold.Status!="HOLD"||hold.Incident!="HNL-CAD-R58-P0"||hold.AffectedHead!="7659c105bc2fdf08a275451ed0ab36fce7620ad7"||len(hold.Conditions)!=5{t.Fatal("incident evidence changed")}
 })
 t.Run("nested workflow fails closed",func(t *testing.T){
  b,e:=os.ReadFile(".github/workflows/cad-mcp-test.yml");if e!=nil{t.Fatal(e)};s:=strings.ReplaceAll(string(b),"\r\n","\n")
  for _,v:=range []string{"security-release-gate:","[ -e SECURITY_RELEASE_HOLD.json ] || [ -L SECURITY_RELEASE_HOLD.json ]","exit 1","native-compile:\n    needs: security-release-gate","installer:\n    needs: [security-release-gate, native-compile]"}{if !strings.Contains(s,v){t.Fatal("missing nested gate",v)}}
  if strings.Contains(s,"continue-on-error:")||strings.Contains(s,"if: always()"){t.Fatal("unexpected gate override")}
 })
 t.Run("prototype compile isolation",func(t *testing.T){
  b,e:=os.ReadFile("native/Hnl.CadMcp.Palette.csproj");if e!=nil{t.Fatal(e)}
  var project struct{Groups []struct{Compile []struct{Include string `xml:"Include,attr"`} `xml:"Compile"`} `xml:"ItemGroup"`;Properties []struct{Default string `xml:"EnableDefaultCompileItems"`} `xml:"PropertyGroup"`}
  if e=xml.Unmarshal(b,&project);e!=nil{t.Fatal(e)}
  explicit:=false;for _,p:=range project.Properties{if p.Default=="false"{explicit=true}}
  if !explicit{t.Fatal("implicit compile items enabled")}
  allowed:=map[string]bool{"../Palette.cs":true,"../LocalVoice.cs":true,"../LocalCredentialVault.cs":true,"../AiChoiceStore.cs":true,"../DrawingAudit.cs":true}
  count:=0;for _,g:=range project.Groups{for _,c:=range g.Compile{if !allowed[c.Include]{t.Fatal("unreviewed compile source",c.Include)};delete(allowed,c.Include);count++}}
  if count!=5||len(allowed)!=0{t.Fatal("native source set changed")}
 })
 t.Run("readme and acceptance scope",func(t *testing.T){
  for file,terms:=range map[string][]string{"README.md":{"SECURITY RELEASE HOLD","not certified compatible versions","isolated mocks","not the active monorepo workflow"},"RUNTIME_ACCEPTANCE_R88.md":{"planning only","no product execution during HOLD","No antivirus exceptions","no certified coverage","exact commit"}}{
   b,e:=os.ReadFile(file);if e!=nil{t.Fatal(e)};for _,v:=range terms{if !strings.Contains(string(b),v){t.Fatal(file,v)}}
  }
 })
}
