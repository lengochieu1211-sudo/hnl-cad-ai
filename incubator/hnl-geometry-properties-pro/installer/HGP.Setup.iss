#ifdef NativeOnly
#define AppTitle "HNL Geometry Properties Pro C# NATIVE TEST"
#else
#define AppTitle "HNL Geometry Properties Pro TEST"
#endif
#define AppVer "0.1.45"
#ifndef SetupOutput
#define SetupOutput "HNL_Geometry_Properties_Pro_0.1.45_TEST_Setup_x64"
#endif
#ifndef BuildStamp
#define BuildStamp "--/--/---- --:--"
#endif
[Setup]
AppId={{BB12D193-AB77-458B-8C97-EA30C01C5DA6}
AppName={#AppTitle}
AppVersion={#AppVer}
AppPublisher=HNL Tool
VersionInfoVersion=0.1.45.0
#ifdef NativeOnly
VersionInfoDescription=HGP C# NATIVE TEST • {#BuildStamp}
#else
VersionInfoDescription=HNL Geometry Properties Pro TEST • {#BuildStamp}
#endif
DefaultDirName={commonpf}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename={#SetupOutput}
SetupIconFile=..\artifacts\installer-assets\HNL-HGP.ico
WizardSmallImageFile=..\artifacts\installer-assets\HNL-HGP-Small.bmp
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupLogging=yes
UninstallDisplayIcon={app}\Assets\HNL-HGP.ico

[Tasks]
Name: "cad25net10"; Description: "AutoCAD 2025 Update 1.4 trở lên – .NET 10"; GroupDescription: "Chọn đúng bản cập nhật AutoCAD đang dùng (nếu có):"; Flags: unchecked
Name: "cad26net10"; Description: "AutoCAD 2026 Update 1.2 trở lên – .NET 10"; GroupDescription: "Chọn đúng bản cập nhật AutoCAD đang dùng (nếu có):"; Flags: unchecked

[Files]
Source: "..\artifacts\bridges\*"; DestDir: "{app}\Contents"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "..\artifacts\installer-assets\HNL-HGP.ico"; DestDir: "{app}\Assets"; Flags: ignoreversion
Source: "..\artifacts\manifests\PackageContents-8-8.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is88
Source: "..\artifacts\manifests\PackageContents-10-8.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is108
Source: "..\artifacts\manifests\PackageContents-8-10.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is810
Source: "..\artifacts\manifests\PackageContents-10-10.xml"; DestDir: "{app}"; DestName: "PackageContents.xml"; Flags: ignoreversion; Check: Is1010
#ifdef NativeOnly
Source: "..\NATIVE-READ-ME.md"; DestDir: "{app}"; DestName: "README.md"; Flags: ignoreversion
#else
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
#endif
Source: "..\NATIVE-PARITY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\artifacts\BUILD.txt"; DestDir: "{app}"; Flags: ignoreversion

#ifndef NativeOnly
Source: "{src}\HGP_TKT_V101_ORIGINAL.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_TKT_V101_EXEC.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_FM_ORIGINAL.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_FM_EXEC.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_BAS_ORIGINAL.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_BAS_EXEC.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_LA_ORIGINAL.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_LA_EXEC.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_OFT_ORIGINAL.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
Source: "{src}\HGP_OFT_EXEC.lsp"; DestDir: "{app}\Resources"; Flags: external ignoreversion
#endif

[Code]
#ifndef NativeOnly
function SourceOK(Path, Hash: String): Boolean;
begin
  Result := False;
  if FileExists(Path) then
  begin
#ifdef FixtureSourceSHA
    Result := CompareText(GetSHA256OfFile(Path), '{#FixtureSourceSHA}') = 0;
#else
    Result := CompareText(GetSHA256OfFile(Path), Hash) = 0;
#endif
  end;
end;
#endif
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
  if not Result then begin MsgBox('Đóng AutoCAD trước khi cài HGP TEST.',mbError,MB_OK); exit; end;
#ifdef NativeOnly
  Result := not DirExists(ExpandConstant('{commonpf}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle\Resources'));
  if not Result then SuppressibleMsgBox('Gỡ HGP TEST chuyển đổi cũ trước khi cài bản C# độc lập; bộ cài không xóa dữ liệu của anh.',mbError,MB_OK,IDOK);
#else
  Result :=
    SourceOK(ExpandConstant('{src}\HGP_TKT_V101_ORIGINAL.lsp'), '3bfc0008b138aeff573285a133918f60bb977b22a9e1d5feae2db58003a063bf') and
    SourceOK(ExpandConstant('{src}\HGP_TKT_V101_EXEC.lsp'), '13a36629edb4d99965e8c1a3b3a348163db51cc94c2d5449ce9fe3d7ff0a530a') and
    SourceOK(ExpandConstant('{src}\HGP_FM_ORIGINAL.lsp'), 'ec8275383c29db25e8f47527fcb720df1640cb59a312358ac1e23474b1edb7f5') and
    SourceOK(ExpandConstant('{src}\HGP_FM_EXEC.lsp'), '4a5e38f54f730c956a23e9de652f835071aa201627f1daa43be4250e5546d4a5') and
    SourceOK(ExpandConstant('{src}\HGP_BAS_ORIGINAL.lsp'), '829dc850da8ca87dd06cf303002ae29f4c93840bf41646e9555341a6fdf31d04') and
    SourceOK(ExpandConstant('{src}\HGP_BAS_EXEC.lsp'), 'b51007c157a34554ec8f2f660c73f5d389d959ce44c18ccf7ccc68c7a6b42aaf') and
    SourceOK(ExpandConstant('{src}\HGP_LA_ORIGINAL.lsp'), '56e9788c54b5373aba1ad39b655ce7c9ab35feb30d09a45a9cc99acce790e766') and
    SourceOK(ExpandConstant('{src}\HGP_LA_EXEC.lsp'), 'e07044d8c5b908ce06b8c4bcbc5a06e518fd49ca9b0f69306a4567e647b455d4') and
    SourceOK(ExpandConstant('{src}\HGP_OFT_ORIGINAL.lsp'), '10d5bb70000c865496d15e8a740d66ad345b68ab9229334519a3177ae2b6946d') and
    SourceOK(ExpandConstant('{src}\HGP_OFT_EXEC.lsp'), '1b403667b4a1d3d60d4e78ba9aaa0a145d24404edb2c3fb1ae453f67aab8d5db');
  if not Result then SuppressibleMsgBox('Thiếu hoặc sai SHA256 payload LISP. Giải nén đầy đủ ZIP riêng, không cài từ EXE đơn lẻ.',mbError,MB_OK,IDOK);
#endif
end;
function InitializeUninstall: Boolean;
begin
  Result := not AcadRunning;
  if not Result then MsgBox('Đóng AutoCAD trước khi gỡ HGP TEST.',mbError,MB_OK);
end;
