package main

import (
	"os"
	"regexp"
	"strings"
	"testing"
)

// Source contract only. Does not compile or execute Inno Setup or the engine.
func TestInstallerEngineIntegrityContract(t *testing.T) {
	raw, err := os.ReadFile("installer/HNL.CadMcp.Setup.iss")
	if err != nil {
		t.Fatal(err)
	}
	s := strings.ReplaceAll(string(raw), "\r\n", "\n")
	t.Run("exact staged hash", func(t *testing.T) {
		want := `#define HnlEngineSHA256 GetSHA256OfFile(AddBackslash(SourcePath) + "..\stage\HNL-CAD-MCP.exe")`
		if strings.Count(s, want) != 1 || strings.Count(s, `Source: "..\stage\HNL-CAD-MCP.exe"`) != 2 {
			t.Fatal("hash and two packaged engine entries must refer to the same staged file")
		}
	})
	t.Run("fail closed hash", func(t *testing.T) {
		for _, want := range []string{
			"function EngineHashMatches(EnginePath: String): Boolean;",
			"if not FileExists(EnginePath) then Exit;",
			"CompareText(GetSHA256OfFile(EnginePath), '{#HnlEngineSHA256}') = 0",
			"except\n    Result := False;",
		} {
			if !strings.Contains(s, want) {
				t.Fatal("missing hash check contract: " + want)
			}
		}
	})
	t.Run("single launch sink", func(t *testing.T) {
		sink := regexp.MustCompile(`(?i)\bExec\s*\(`)
		if len(sink.FindAllStringIndex(s, -1)) != 1 {
			t.Fatal("unexpected unverified direct Exec call")
		}
		guard := "if not EngineHashMatches(EnginePath) then Exit;\n  Result := Exec(EnginePath, Params, WorkingDir, SW_HIDE, ewWaitUntilTerminated, Code);"
		if !strings.Contains(s, guard) {
			t.Fatal("missing immediate fail-closed guard")
		}
	})
	for _, tc := range []struct{ name, call string }{
		{"preflight", `ExecVerifiedEngine(ExpandConstant('{tmp}\HNL-CAD-MCP.exe'), '--setup-preflight', '', Code)`},
		{"uninstall", `ExecVerifiedEngine(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--setup-uninstall-check', '', Code)`},
		{"voice", `ExecVerifiedEngine(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--setup-voice', ExpandConstant('{app}'), Code)`},
		{"optional MCP", `ExecVerifiedEngine(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--configure-mcp ' + IntToStr(Mask), '', Code)`},
	} {
		t.Run(tc.name, func(t *testing.T) {
			if strings.Count(s, tc.call) != 1 {
				t.Fatal("missing verified launch: " + tc.name)
			}
		})
	}
	t.Run("post-install integrity gate", func(t *testing.T) {
		post := strings.Index(s, "if CurStep <> ssPostInstall then Exit;")
		if post < 0 {
			t.Fatal("missing post-install phase")
		}
		tail := s[post:]
		guard := strings.Index(tail, `if not EngineHashMatches(ExpandConstant('{app}\HNL-CAD-MCP.exe')) then begin`)
		voice := strings.Index(tail, "if WizardIsTaskSelected('voicepack') then begin")
		if guard < 0 || voice < 0 || guard >= voice || !strings.Contains(tail[guard:voice], "Exit;") {
			t.Fatal("optional actions could start without post-copy integrity gate")
		}
	})
}
