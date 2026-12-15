#define MyAppName "HNL Tool - CAD MCP Pro"
#define MyAppVersion "0.4.6 TEST R57"
#define MyPublisher "HNL Tool"
#define MySetupBaseName "HNL_CAD_MCP_Pro_Setup_0.4.6_R57_TEST"

[Setup]
AppId={{C784A51B-D120-4E11-8CB9-672DD7ED0E3B}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} v{#MyAppVersion}
AppPublisher={#MyPublisher}
VersionInfoVersion=0.4.6.0
VersionInfoCompany={#MyPublisher}
VersionInfoDescription=HNL CAD MCP Pro AutoCAD 2023-2024 Installer
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion=0.4.6.0
DefaultDirName={localappdata}\HNL\CAD MCP Pro
UsePreviousAppDir=no
UsePreviousTasks=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename={#MySetupBaseName}
SetupIconFile=..\assets\HNL-CAD-MCP.ico
WizardSmallImageFile=..\assets\HNL-Setup-Small.bmp
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
UninstallDisplayName={#MyAppName} v{#MyAppVersion}
UninstallDisplayIcon={app}\HNL-CAD-MCP.exe
CreateUninstallRegKey=yes
CloseApplications=no
RestartApplications=no
SetupLogging=yes
SetupMutex=HNL.CadMcp.Pro.InnoSetup

[Messages]
ButtonNext=Tiếp &theo >
ButtonBack=< &Quay lại
ButtonInstall=&Cài đặt
ButtonFinish=&Hoàn tất
ButtonCancel=&Hủy
WelcomeLabel1=Chào mừng đến với HNL CAD MCP Pro
WelcomeLabel2=Bộ cài [name/ver] cho AutoCAD 2023 và 2024 (64-bit).%n%nPlugin Palette .NET và AI Engine được đóng gói sẵn. HNL Voice được tải tự động nếu giữ tùy chọn cài giọng nói (khoảng 240 MB). Không cần PowerShell hoặc gói tiếng Việt Windows.%n%nHãy đóng AutoCAD và các ứng dụng AI đang sử dụng HNL MCP trước khi tiếp tục.
FinishedHeadingLabel=Hoàn tất cài đặt HNL CAD MCP Pro
FinishedLabelNoIcons=Khởi động AutoCAD 2023 hoặc 2024, gõ HNLCADAI để mở bảng AI.%n%nNếu chọn HNL Voice, trình cài đã thử tải và kiểm tra engine/model. Xem Cài đặt > Giọng nói nếu cần thử lại.%n%nGõ HNLCADTEST để thử vẽ trực tiếp, HNLCADAUDIT để đọc bản vẽ. Mở Cài đặt để chọn nhà cung cấp AI và model. Xem mục Kết nối AI Desktop hoặc Start Menu > HNL CAD MCP Pro. ChatGPT cần kích hoạt plugin theo quyền tài khoản.%n%nPhiên bản TEST - chưa nghiệm thu Runtime Golden.
BeveledLabel=HNL Tool | CAD MCP Pro | 0.4.6 TEST R57

[Tasks]
Name: "voicepack"; Description: "Cài tự động Nói và Đọc tiếng Việt (tải khoảng 240 MB một lần; dùng offline sau khi cài)"; GroupDescription: "HNL Voice tiếng Việt"
Name: "claudemcp"; Description: "Kết nối Claude Desktop (MCP cục bộ)"; GroupDescription: "Kết nối AI bên ngoài (tùy chọn)"; Flags: unchecked
Name: "geminimcp"; Description: "Cấu hình Gemini CLI"; GroupDescription: "Kết nối AI bên ngoài (tùy chọn)"; Flags: unchecked
Name: "codexmcp"; Description: "Kết nối Codex Local (chế độ local)"; GroupDescription: "Kết nối AI bên ngoài (tùy chọn)"; Flags: unchecked

[Files]
; Extract exactly the staged engine for preflight, not a separate downloader.
Source: "..\stage\HNL-CAD-MCP.exe"; Flags: dontcopy
Source: "..\stage\HNL-CAD-MCP.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\stage\Contents\2023\Hnl.CadMcp.Palette.dll"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle\Contents\2023"; Flags: ignoreversion
Source: "..\stage\Contents\2024\Hnl.CadMcp.Palette.dll"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle\Contents\2024"; Flags: ignoreversion
Source: "..\stage\Contents\hnl.lsp"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle\Contents"; Flags: ignoreversion
Source: "..\stage\Contents\hnl-ai.dcl"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle\Contents"; Flags: ignoreversion
Source: "..\stage\Contents\HNL-CAD-MCP.ico"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle\Contents"; Flags: ignoreversion
; Manifest last: never activate a version whose DLL was not packaged.
Source: "..\stage\PackageContents.xml"; DestDir: "{userappdata}\Autodesk\ApplicationPlugins\HNL.CadMcp.bundle"; Flags: ignoreversion

; Desktop resources contain only generic code, no customer CAD or credentials.
Source: "..\stage\Desktop\*"; DestDir: "{app}\Desktop"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\HNL CAD MCP Pro\Cai HNL Voice tieng Viet"; Filename: "{app}\Desktop\Setup-Voice.cmd"
Name: "{userprograms}\HNL CAD MCP Pro\Ket noi AI Desktop"; Filename: "{app}\Desktop\START_HERE.html"
Name: "{userprograms}\HNL CAD MCP Pro\Dang ky ChatGPT Desktop"; Filename: "{app}\Desktop\Configure-ChatGPT.cmd"
Name: "{userprograms}\HNL CAD MCP Pro\Cau hinh Claude Desktop"; Filename: "{app}\Desktop\Configure-Claude.cmd"
Name: "{userprograms}\HNL CAD MCP Pro\Kiem tra MCP"; Filename: "{app}\Desktop\Check-Desktop.cmd"
Name: "{userprograms}\HNL CAD MCP Pro\Thu MCP Engine"; Filename: "{app}\Desktop\Probe-Engine.cmd"
Name: "{userprograms}\HNL CAD MCP Pro\Thu ket noi AutoCAD"; Filename: "{app}\Desktop\Probe-CAD.cmd"

[Dirs]
Name: "{app}\sessions"; Flags: uninsneveruninstall

[Code]
var CadSummary: String;

function AutoCADDetected(ReleaseKey: String): Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SOFTWARE\Autodesk\AutoCAD\' + ReleaseKey) or
            RegKeyExists(HKCU64, 'SOFTWARE\Autodesk\AutoCAD\' + ReleaseKey);
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  CadSummary := '';
  if AutoCADDetected('R24.2') then CadSummary := CadSummary + 'AutoCAD 2023' + #13#10;
  if AutoCADDetected('R24.3') then CadSummary := CadSummary + 'AutoCAD 2024' + #13#10;
  if CadSummary = '' then begin
    CadSummary := 'Chưa phát hiện AutoCAD 2023/2024 trong Registry.';
    if not WizardSilent then
      Result := MsgBox(CadSummary + #13#10 + 'Bạn vẫn có thể cài plugin trước. Tiếp tục?', mbConfirmation, MB_YESNO) = IDYES;
  end else if not WizardSilent then
    Result := MsgBox('Đã phát hiện:' + #13#10 + CadSummary + #13#10 + 'Tiếp tục cài HNL CAD MCP Pro?', mbConfirmation, MB_YESNO) = IDYES;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := 'Không thể kiểm tra điều kiện cài đặt. Đóng AutoCAD và HNL MCP rồi thử lại.';
  if not FileExists(ExpandConstant('{tmp}\HNL-CAD-MCP.exe')) then
    ExtractTemporaryFile('HNL-CAD-MCP.exe');
  if Exec(ExpandConstant('{tmp}\HNL-CAD-MCP.exe'), '--setup-preflight', '', SW_HIDE, ewWaitUntilTerminated, Code) then begin
    Log(Format('HNL preflight exit code: %d', [Code]));
    if Code = 0 then Result := ''
    else if Code = 2 then Result := 'AutoCAD hoặc HNL MCP đang chạy, hoặc không kiểm tra được tiến trình. Hãy đóng các ứng dụng rồi thử lại.'
    else Result := 'Không thể sao lưu bản cài hiện tại hoặc thu hồi quyền MCP. Không cập nhật plugin. Xem nhật ký.';
  end;
end;

function InitializeUninstall: Boolean;
var Code: Integer;
begin
  Result := False;
  if Exec(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--setup-uninstall-check', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := Code = 0;
  if not Result then
    MsgBox('Hãy đóng AutoCAD và HNL MCP trước khi gỡ. Nếu thiếu AI Engine, hãy cài sửa chữa trước.', mbError, MB_OK);
end;

// Configure external clients only after the native payload has been installed.
procedure CurStepChanged(CurStep: TSetupStep);
var Mask, Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  if WizardIsTaskSelected('voicepack') then begin
    Log('HNL Voice task selected: yes');
    WizardForm.StatusLabel.Caption := 'Đang tải và xác minh HNL Voice tiếng Việt...';
    Code := -1;
    if Exec(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--setup-voice', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, Code) then
      Log(Format('HNL Voice setup exit code: %d', [Code]));
    if Code <> 0 then begin
      Log('HNL Voice not ready; see voice-setup.log. CAD installation preserved.');
      if not WizardSilent then MsgBox('Plugin CAD đã cài. HNL Voice chưa sẵn sàng. Kiểm tra kết nối mạng hoặc gói Voice hiện có. Có thể thử lại từ Cài đặt > Giọng nói. Nhật ký: ' + ExpandConstant('{app}\voice-setup.log'), mbInformation, MB_OK);
    end;
  end else Log('HNL Voice task selected: no');
  Mask := 0;
  if WizardIsTaskSelected('claudemcp') then Mask := Mask + 1;
  if WizardIsTaskSelected('geminimcp') then Mask := Mask + 2;
  if WizardIsTaskSelected('codexmcp') then Mask := Mask + 4;
  if Mask = 0 then Exit;
  Code := -1;
  if Exec(ExpandConstant('{app}\HNL-CAD-MCP.exe'), '--configure-mcp ' + IntToStr(Mask), '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Log(Format('HNL optional MCP configuration exit code: %d', [Code]));
  if Code <> 0 then begin
    Log('HNL optional MCP configuration incomplete; native Palette installation unchanged.');
    if not WizardSilent then
      MsgBox('Plugin AutoCAD đã cài. Một số cấu hình MCP chưa được thêm (có thể trùng hoặc ứng dụng đang mở). Kiểm tra cấu hình AI riêng. Không cần cài lại plugin.', mbInformation, MB_OK);
  end;
end;
