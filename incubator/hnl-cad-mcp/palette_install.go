package main

import (
	"fmt"
	"io"
	"path/filepath"
	"strings"
)

// Native DLL and manifest only activated after all requested builds succeed.
func preparePalettes(app string, built map[string][]byte) ([]byte, []coreFile, error) {
	var files []coreFile
	if len(built) == 0 {
		return nil, nil, fmt.Errorf("Không có DLL Palette để cài đặt")
	}
	root := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle")
	xml := string(bundle)
	var components strings.Builder
	for _, item := range []struct{ year, series string }{{"2023", "R24.2"}, {"2024", "R24.3"}} {
		b, ok := built[item.year]
		if !ok {
			continue
		}
		rel := "Contents/" + item.year + "/Hnl.CadMcp.Palette.dll"
		path := filepath.Join(root, filepath.FromSlash(rel))
		files = append(files, coreFile{path, b})
		fmt.Fprintf(&components, "  <Components Description=\"Native AI Palette %s\">\n    <RuntimeRequirements OS=\"Win64\" Platform=\"AutoCAD*\" SeriesMin=\"%s\" SeriesMax=\"%s\" />\n    <ComponentEntry AppName=\"HNLCadMcpPalette%s\" Version=\"0.4.6\" ModuleName=\"./%s\" LoadOnAutoCADStartup=\"False\" LoadOnCommandInvocation=\"True\">\n      <Commands GroupName=\"HNL_CAD_MCP\"><Command Global=\"HNLCADAI\" Local=\"HNLCADAI\"/><Command Global=\"HNLAI\" Local=\"HNLAI\"/><Command Global=\"HNLCADTEST\" Local=\"HNLCADTEST\"/></Commands>\n    </ComponentEntry>\n  </Components>\n", item.year, item.series, item.series, item.year, rel)
	}
	if components.Len() == 0 {
		return nil, nil, fmt.Errorf("Không có DLL Palette phù hợp phiên bản AutoCAD")
	}
	xml = strings.Replace(xml, "</ApplicationPackage>", components.String()+"</ApplicationPackage>", 1)
	return []byte(xml), files, nil
}

func stagePalettes(app string, built map[string][]byte, log io.Writer) ([]byte, error) {
	xml, files, err := preparePalettes(app, built)
	if err != nil {
		return nil, err
	}
	if err = applyCoreFiles(files, log, backed); err != nil {
		return nil, err
	}
	return xml, nil
}

func installPalettes(app string, built map[string][]byte, log io.Writer) error {
	xml, files, err := preparePalettes(app, built)
	if err != nil {
		return err
	}
	path := filepath.Join(app, "Autodesk", "ApplicationPlugins", "HNL.CadMcp.bundle", "PackageContents.xml")
	return applyCoreFiles(append(files, coreFile{path, xml}), log, backed)
}
