package main

import (
	"encoding/xml"
	"os"
	"strings"
	"testing"
)

func TestMatrix(t *testing.T) {
	f, e := os.Open("payload/compatibility.csv")
	if e != nil {
		t.Fatal(e)
	}
	defer f.Close()
	ts, e := targets(f)
	if e != nil {
		t.Fatal(e)
	}
	if len(ts) != 15 {
		t.Fatal(len(ts))
	}
	names := map[string]bool{}
	for _, v := range ts {
		if names[bundleName(v)] {
			t.Fatal("duplicate")
		}
		names[bundleName(v)] = true
		var x struct{ XMLName xml.Name }
		if e := xml.Unmarshal([]byte(manifest(v)), &x); e != nil || x.XMLName.Local != "ApplicationPackage" {
			t.Fatal(e)
		}
		if !strings.Contains(manifest(v), `<Command Global="LMP" Local="LMP" />`){t.Fatal("alias absent")}
  if !strings.Contains(manifest(v), `SeriesMin="`+v.Series+`" SeriesMax="`+v.Series+`"`) {
			t.Fatal(v)
		}
	}
}
func TestRuntime(t *testing.T) {
	x := Target{2025, "R25.0", "net8.0-windows", "net10.0-windows"}
	cases := []struct{ data, want string }{{`{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"8.0.0"}}}`, x.Framework}, {`{"runtimeOptions":{"frameworks":[{"name":"Microsoft.NETCore.App","version":"10.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}`, x.Updated}, {`{"runtimeOptions":{"frameworks":[{"name":"Microsoft.NETCore.App","version":"8.0.0"},{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}]}}`, ""}, {`{}`, ""}, {`broken`, ""}}
	for _, c := range cases {
		g, e := framework(x, []byte(c.data))
		if g != c.want || (c.want == "") != (e != nil) {
			t.Fatalf("%s: %s %v", c.data, g, e)
		}
	}
	if !seriesMatches(x, 25, 0) || seriesMatches(x, 25, 1) {
		t.Fatal("series check")
	}
}
func TestBadMatrix(t *testing.T) {
	if _, e := targets(strings.NewReader("bad")); e == nil {
		t.Fatal("accepted bad matrix")
	}
}

func TestStartupManifestExactHostAndNoAutomaticPalette(t *testing.T){
 type req struct {OS string `xml:"OS,attr"`; Platform string `xml:"Platform,attr"`; Min string `xml:"SeriesMin,attr"`; Max string `xml:"SeriesMax,attr"`}
 type command struct {Global string `xml:"Global,attr"`; Local string `xml:"Local,attr"`; Startup string `xml:"StartupCommand,attr"`}
 type component struct {Module string `xml:"ModuleName,attr"`; Startup string `xml:"LoadOnAutoCADStartup,attr"`; Demand string `xml:"LoadOnCommandInvocation,attr"`; Appearance string `xml:"LoadOnAppearance,attr"`; Req req `xml:"RuntimeRequirements"`; Commands []command `xml:"Commands>Command"`}
 type pkg struct {Version string `xml:"AppVersion,attr"`; Product string `xml:"ProductCode,attr"`; Upgrade string `xml:"UpgradeCode,attr"`; Req req `xml:"RuntimeRequirements"`; Components []component `xml:"Components>ComponentEntry"`}
 for _,v:=range []Target{{2023,"R24.2","net48",""},{2027,"R26.0","net10.0-windows",""}}{
  var now,prior pkg
  if e:=xml.Unmarshal([]byte(manifest(v)),&now);e!=nil{t.Fatal(e)}
  if e:=xml.Unmarshal([]byte(previousSystemManifest(v)),&prior);e!=nil{t.Fatal(e)}
  if now.Version!="2.2.3.1"||now.Product==prior.Product||now.Upgrade!=prior.Upgrade{t.Fatal("package update identity mismatch")}
  wanted:=req{"Win64","AutoCAD",v.Series,v.Series}
  if now.Req!=wanted||len(now.Components)!=1{t.Fatal("root host restriction or component count invalid")}
  c:=now.Components[0]
  if c.Req!=wanted||c.Module!="./Contents/Windows/HnlLayout.dll"||c.Startup!="True"||c.Demand!="True"||c.Appearance!="True"{t.Fatal("autoload reasons or component host restriction invalid")}
  if len(c.Commands)!=2||c.Commands[0]!=(command{"LTO","LTO",""})||c.Commands[1]!=(command{"LMP","LMP",""}){t.Fatal("command declaration or automatic UI launch invalid")}
 }
}
