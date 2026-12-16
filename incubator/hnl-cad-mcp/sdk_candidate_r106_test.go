package main

import (
 "encoding/xml"
 "os"
 "strings"
 "testing"
)

// Configuration review only; no SDK restore, MSBuild, DLL or CAD execution.
func TestSdkCandidateConfigR106(t *testing.T) {
 b,e:=os.ReadFile("native/Hnl.CadMcp.Palette.csproj");if e!=nil{t.Fatal(e)}
 var project struct{
  Groups []struct{
   API string `xml:"AcadApiVersion"`
   Framework string `xml:"TargetFramework"`
   Platform string `xml:"PlatformTarget"`
  } `xml:"PropertyGroup"`
  Items []struct{ Packages []struct{
   Include string `xml:"Include,attr"`
   Version string `xml:"Version,attr"`
   Exclude string `xml:"ExcludeAssets,attr"`
  } `xml:"PackageReference"` } `xml:"ItemGroup"`
  Targets []struct{
   Name string `xml:"Name,attr"`
   Before string `xml:"BeforeTargets,attr"`
   Errors []struct{Condition string `xml:"Condition,attr"`} `xml:"Error"`
  } `xml:"Target"`
 }
 if e=xml.Unmarshal(b,&project);e!=nil{t.Fatal(e)}
 if len(project.Groups)!=1||project.Groups[0].API!="24.2.0"||project.Groups[0].Framework!="net48"||project.Groups[0].Platform!="x64"{t.Fatal("2023 default / framework / architecture changed")}
 n:=0
 for _,g:=range project.Items{for _,p:=range g.Packages{if p.Include=="AutoCAD.NET"{n++;if p.Version!="[$(AcadApiVersion)]"||p.Exclude!="runtime"{t.Fatal("SDK must be exact reference-only package",p)}}}}
 if n!=1{t.Fatal("unexpected SDK reference count",n)}
 n=0
 for _,target:=range project.Targets{if target.Name!="ValidateHnlAcadSdkCandidate"{continue};n++
  if target.Before!="PrepareForBuild;CollectPackageReferences"||len(target.Errors)!=2{t.Fatal("candidate configuration guard missing")}
  if target.Errors[0].Condition!="'$(AcadApiVersion)' != '24.0.0' And '$(AcadApiVersion)' != '24.1.51000' And '$(AcadApiVersion)' != '24.2.0' And '$(AcadApiVersion)' != '24.3.0'"{t.Fatal("exact SDK allowlist drift")}
  if target.Errors[1].Condition!="'$(TargetFramework)' != 'net48' Or '$(PlatformTarget)' != 'x64'"{t.Fatal("framework/architecture guard drift")}
 }
 if n!=1{t.Fatal("missing or duplicated SDK candidate guard")}
}

func TestSdkCandidateNotPackagedR106(t *testing.T){
 // The candidate list does not grant installer inclusion or actual compatibility.
 for _,f:=range []string{"scripts/stage_installer.py","scripts/build-professional-installer.ps1","palette_install.go","palette_install_windows.go","installer/HNL.CadMcp.Setup.iss",".github/workflows/cad-mcp-test.yml"}{
  b,e:=os.ReadFile(f);if e!=nil{t.Fatal(e)}
  s:=string(b)
  for _,unexpected:=range []string{"24.0.0","24.1.51000","R24.0","R24.1","native-out/2021","native-out/2022"}{
   // R24.1 is not a prefix of configured R24.2/R24.3.
   if strings.Contains(s,unexpected){t.Fatal("unreviewed candidate staging/installer expansion",f,unexpected)}
  }
 }
}
