package main

import (
	"encoding/csv"
	"encoding/json"
	"fmt"
	"io"
	"path/filepath"
	"strconv"
	"strings"
)

type Target struct {
	Year                       int
	Series, Framework, Updated string
}

func targets(r io.Reader) ([]Target, error) {
	records, e := csv.NewReader(r).ReadAll()
	if e != nil {
		return nil, e
	}
	if len(records) != 16 {
		return nil, fmt.Errorf("invalid target matrix")
	}
	out := []Target{}
	for i, v := range records[1:] {
		if len(v) != 5 {
			return nil, fmt.Errorf("invalid row")
		}
		y, e := strconv.Atoi(v[0])
		if e != nil || y != 2013+i || v[4] != "x64" {
			return nil, fmt.Errorf("invalid year/platform")
		}
		out = append(out, Target{y, v[1], v[2], v[3]})
	}
	return out, nil
}
func framework(t Target, data []byte) (string, error) {
	if t.Updated == "" {
		return t.Framework, nil
	}
	type F struct{ Name, Version string }
	var cfg struct {
		RuntimeOptions struct {
			Framework                      F
			Frameworks, IncludedFrameworks []F
		}
	}
	if e := json.Unmarshal(data, &cfg); e != nil {
		return "", fmt.Errorf("runtimeconfig: %w", e)
	}
	fs := append([]F{cfg.RuntimeOptions.Framework}, cfg.RuntimeOptions.Frameworks...)
	fs = append(fs, cfg.RuntimeOptions.IncludedFrameworks...)
	major := ""
	for _, f := range fs {
		if f.Name != "Microsoft.NETCore.App" && f.Name != "Microsoft.WindowsDesktop.App" {
			continue
		}
		m := strings.Split(f.Version, ".")[0]
		if (m != "8" && m != "10") || (major != "" && major != m) {
			return "", fmt.Errorf("ambiguous runtime")
		}
		major = m
	}
	switch major {
	case "8":
		return t.Framework, nil
	case "10":
		return t.Updated, nil
	}
	return "", fmt.Errorf("missing runtime version")
}
func seriesMatches(t Target, major, minor uint32) bool {
	return t.Series == fmt.Sprintf("R%d.%d", major, minor)
}
func bundleName(t Target) string { return fmt.Sprintf("HNL.LayoutManager.TEST.%d.bundle", t.Year) }
func legacyManifest(t Target) string {
	return fmt.Sprintf(`<?xml version="1.0" encoding="utf-8"?>
<ApplicationPackage SchemaVersion="1.0" AutodeskProduct="AutoCAD" Name="HNL Tool Layout Manager TEST %d" AppVersion="2.2.0" ProductCode="{E4575419-2674-4560-8DBA-36D89A00%04d}" UpgradeCode="{89E5C837-7C0A-4E6D-8A26-8118452C%04d}" Description="HNL Layout Manager TEST">
 <CompanyDetails Name="HNL Tool" />
 <Components><RuntimeRequirements OS="Win64" Platform="AutoCAD" SeriesMin="%s" SeriesMax="%s" />
 <ComponentEntry AppName="HNL Layout Manager" Version="2.2.0" ModuleName="./Contents/Windows/HnlLayout.dll" AppType=".Net" LoadOnCommandInvocation="True" LoadOnAutoCADStartup="False"><Commands GroupName="HNL_LAYOUT"><Command Global="LTO" Local="LTO" /></Commands></ComponentEntry>
 </Components>
</ApplicationPackage>`, t.Year, t.Year, t.Year, t.Series, t.Series)
}
func previousSystemManifest(t Target) string {
 return strings.Replace(legacyManifest(t), `<Command Global="LTO" Local="LTO" />`, `<Command Global="LTO" Local="LTO" /><Command Global="LMP" Local="LMP" />`,1)
}
// Startup loads the single managed component and registers both commands.
// No StartupCommand is set: the palette opens only when the user invokes LTO/LMP.
// Keep the old system manifest byte-exact for safe replacement of 247da1f.
func manifest(t Target) string {
 return fmt.Sprintf(`<?xml version="1.0" encoding="utf-8"?>
<ApplicationPackage SchemaVersion="1.0" Name="HNL Tool Layout Manager TEST %d" AppVersion="2.2.3.1" ProductCode="{E4575419-2674-4560-8DBA-36D89A01%04d}" UpgradeCode="{89E5C837-7C0A-4E6D-8A26-8118452C%04d}" Description="HNL Layout Manager TEST">
 <CompanyDetails Name="HNL Tool" />
 <RuntimeRequirements OS="Win64" Platform="AutoCAD" SeriesMin="%s" SeriesMax="%s" />
 <Components Description="HNL Layout Manager Pro TEST">
  <ComponentEntry AppName="HNL Layout Manager" Version="2.2.3.1" ModuleName="./Contents/Windows/HnlLayout.dll" AppDescription="HNL Layout Manager Pro TEST | AutoCAD %d" LoadOnAutoCADStartup="True" LoadOnCommandInvocation="True" LoadOnAppearance="True">
   <RuntimeRequirements OS="Win64" Platform="AutoCAD" SeriesMin="%s" SeriesMax="%s" />
   <Commands GroupName="HNL_LAYOUT"><Command Global="LTO" Local="LTO" /><Command Global="LMP" Local="LMP" /></Commands>
  </ComponentEntry>
 </Components>
</ApplicationPackage>`, t.Year,t.Year,t.Year,t.Series,t.Series,t.Year,t.Series,t.Series)
}
func dllPath(root string) string { return filepath.Join(root, "Contents", "Windows", "HnlLayout.dll") }
