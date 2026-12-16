package main

import (
	"os"
	"strings"
	"testing"
)

func TestInnoInstallerContract(t *testing.T) {
	b, e := os.ReadFile("installer/HNL.CadMcp.Setup.iss")
	if e != nil {
		t.Fatal(e)
	}
	s := string(b)
	for _, want := range []string{"WizardStyle=modern", "PrivilegesRequired=lowest", "CreateUninstallRegKey=yes", "SetupLogging=yes", "InitializeUninstall", "--setup-preflight", "HNLCADAI", "Contents\\2023\\Hnl.CadMcp.Palette.dll", "Contents\\2024\\Hnl.CadMcp.Palette.dll", "WizardSmallImageFile=..\\assets\\HNL-Setup-Small.bmp"} {
		if !strings.Contains(s, want) {
			t.Errorf("missing %s", want)
		}
	}
	if strings.Contains(s, "[InstallDelete]") || strings.Contains(s, "[UninstallDelete]") || strings.Contains(s, "DelTree(") {
		t.Fatal("recursive deletion forbidden")
	}
	if strings.LastIndex(s, "Source: \"..\\stage\\PackageContents.xml\"") < strings.LastIndex(s, "Source: \"..\\stage\\Contents\\2024") {
		t.Fatal("manifest before DLL")
	}
}
func TestProfessionalCIUsesBothNativeArtifacts(t *testing.T) {
	b, e := os.ReadFile(".github/workflows/cad-mcp-test.yml")
	if e != nil {
		t.Fatal(e)
	}
	s := string(b)
	for _, v := range []string{"needs: [security-release-gate, native-compile]", "native-out/2023", "native-out/2024", "build-professional-installer.ps1 -UsePrebuilt"} {
		if !strings.Contains(s, v) {
			t.Errorf("missing %s", v)
		}
	}
	if strings.Contains(s, "python build.py") {
		t.Fatal("legacy build used")
	}
}

func TestProfessionalLogoAndVersionGate(t *testing.T) {
	b, e := os.ReadFile("scripts/build-professional-installer.ps1")
	if e != nil {
		t.Fatal(e)
	}
	for _, s := range []string{"verify_branding.py", "verify_setup_icon.py", "GetAssemblyName", "0.4.6.0", "Get-FileHash"} {
		if !strings.Contains(string(b), s) {
			t.Fatal("missing gate", s)
		}
	}
	b, e = os.ReadFile("scripts/stage_installer.py")
	if e != nil {
		t.Fatal(e)
	}
	for _, s := range []string{"LoadOnAutoCADStartup='False'", "LoadOnCommandInvocation='True'", "'HNLCADAI','HNLAI'", "Separate native artifacts required"} {
		if !strings.Contains(string(b), s) {
			t.Fatal("missing stage gate", s)
		}
	}
}

func TestProfessionalNativeSDKProvenance(t *testing.T) {
	for file, parts := range map[string][]string{
		"native/Hnl.CadMcp.Palette.csproj":         {"0.4.6-test+acad$(AcadApiVersion)", "IncludeSourceRevisionInInformationalVersion"},
		"scripts/build-professional-installer.ps1": {"24.2.0", "24.3.0", "ProductVersion", "build-info.json", "$meta.commit -ne $env:GITHUB_SHA", "$meta.sha256"},
		".github/workflows/cad-mcp-test.yml":       {"native-out/build-info.json", "commit=$env:GITHUB_SHA", "${{ matrix.api }}", "Get-FileHash"},
		"Palette.cs":                               {"Đã chuyển bản vẽ trong lúc AI xử lý", "ReferenceEquals(AcApp.DocumentManager.MdiActiveDocument,target)"},
	} {
		b, err := os.ReadFile(file)
		if err != nil {
			t.Fatal(err)
		}
		for _, part := range parts {
			if !strings.Contains(string(b), part) {
				t.Errorf("%s missing %s", file, part)
			}
		}
	}
}

func TestInnoConfigOnlyContract(t *testing.T) {
	b, e := os.ReadFile("installer/HNL.CadMcp.Setup.iss")
	if e != nil {
		t.Fatal(e)
	}
	for _, part := range []string{"[Tasks]", "Flags: unchecked", "ssPostInstall", "--configure-mcp ", "WizardIsTaskSelected"} {
		if !strings.Contains(string(b), part) {
			t.Fatal("missing", part)
		}
	}
	if strings.Contains(string(b), "--install-selected") {
		t.Fatal("Inno must never invoke legacy compiler installer")
	}
}

func TestVoiceDefaultUpgradeR54(t *testing.T) {
 b,e:=os.ReadFile("installer/HNL.CadMcp.Setup.iss");if e!=nil{t.Fatal(e)}
 s:=string(b);if !strings.Contains(s,"UsePreviousTasks=no"){t.Fatal("old task selection can suppress voice")}
 found:=false
 for _,line:=range strings.Split(s,"\n"){if strings.HasPrefix(line,`Name: "voicepack";`){found=true;if strings.Contains(line,"Flags:") {t.Fatal("voice must default on, including upgrade")}}}
 if !found{t.Fatal("missing voice task")}
 for _,name:=range []string{"claudemcp","geminimcp","codexmcp"}{found=false;for _,line:=range strings.Split(s,"\n"){if strings.HasPrefix(line,`Name: "`+name+`";`){found=true;if !strings.Contains(line,"Flags: unchecked"){t.Fatal("AI configuration must remain opt-in")}}};if !found{t.Fatal("missing AI task")}}
}
