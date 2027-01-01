#define AppTitle "HNL Drawing Detail Pro TEST"
#define AppVer "0.1.2"
#ifndef BuildStamp
#define BuildStamp "--/--/---- --:--"
#endif
[Setup]
AppId={{251EA12E-7904-4910-B9B2-CCA15050507B}
AppName={#AppTitle}
AppVersion={#AppVer}
AppPublisher=HNL Tool
VersionInfoVersion=0.1.2.0
VersionInfoDescription=HNL Drawing Detail Pro TEST • {#BuildStamp}
DefaultDirName={commonpf}\Autodesk\ApplicationPlugins\HNL.DrawingDetailPro.bundle
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename=HNL_Drawing_Detail_Pro_0.1.2_TEST_Setup_x64
SetupIconFile=..\artifacts\installer-assets\HNL-HDP.ico
WizardSmallImageFile=..\artifacts\installer-assets\HNL-HDP-Small.bmp
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupLogging=yes
UninstallDisplayIcon={app}\Assets\HNL-HDP.ico

[Tasks]
Name: "cad25net10"; Description: "AutoCAD 2025 Update 1.4 trở lên – .NET 10"; GroupDescription: "Chọn đúng bản cập nhật AutoCAD đang dùng (nếu có):"; Flags: unchecked
Name: "cad26net10"; Description: "AutoCAD 2026 Update 1.2 trở lên – .NET 10"; GroupDescription: "Chọn đúng bản cập nhật AutoCAD đang dùng (nếu có):"; Flags: unchecked

[Files]
Source: "..\artifacts\bridges\*"; DestDir: "{app}\Contents"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "..\artifacts\installer-assets\HNL-HDP.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "..\artifacts\manifests\PackageContents-8-8.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is88
Source: "..\artifacts\manifests\PackageContents-10-8.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is108
Source: "..\artifacts\manifests\PackageContents-8-10.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is810
Source: "..\artifacts\manifests\PackageContents-10-10.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is1010
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\BUILD.txt"; DestDir: "{app}"; Flags: ignoreversion

[Code]
function Is88: Boolean;
begin Result := not WizardIsTaskSelected('cad25net10') and not WizardIsTaskSelected('cad26net10'); end;
function Is108: Boolean;
begin Result := WizardIsTaskSelected('cad25net10') and not WizardIsTaskSelected('cad26net10'); end;
function Is810: Boolean;
begin Result := not WizardIsTaskSelected('cad25net10') and WizardIsTaskSelected('cad26net10'); end;
function Is1010: Boolean;
begin Result := WizardIsTaskSelected('cad25net10') and WizardIsTaskSelected('cad26net10'); end;
function AcadRunning: Boolean;
var Code: Integer;
begin
  Result := True;
  if Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq acad.exe" | find /I "acad.exe" >nul', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := (Code = 0) or (Code > 1);
end;
function InitializeSetup: Boolean;
begin
  Result := not AcadRunning;
  if not Result then MsgBox('Đóng AutoCAD trước khi cài HDP TEST.',mbError,MB_OK);
end;
function InitializeUninstall: Boolean;
begin
  Result := not AcadRunning;
  if not Result then MsgBox('Đóng AutoCAD trước khi gỡ HDP TEST.',mbError,MB_OK);
end;
