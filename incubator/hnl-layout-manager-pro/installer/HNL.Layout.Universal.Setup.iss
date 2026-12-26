; HCF's native Inno Setup modern wizard, using the same HNL logo master.
; Installation mechanics deliberately remain in the verified Go helper. No
; writes to Program Files, additional uninstall cleanup or elevation here.
#define AppTitle "HNL Layout Manager Pro"
#define AppVersion "2.2.3 PARTIAL TEST"
#define AppPublisher "HNL Tool"
#ifndef SetupOutput
  #define SetupOutput "HNL_Layout_Setup_2_2_3_PARTIAL_TEST"
#endif
#ifndef SetupTargets
  #define SetupTargets "AutoCAD 2015-2027 (verified variants only)"
#endif
#ifndef HelperSha
  #error HelperSha required
#endif

[Setup]
AppId={{BDA6E1C2-29C7-4388-AD3C-55595EC3F3A0}
AppName={#AppTitle}
AppVersion={#AppVersion}
AppVerName={#AppTitle} {#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion=2.2.3.0
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppTitle}
VersionInfoDescription=HNL Layout Manager Pro TEST Installer
DefaultDirName={tmp}\HNL-Layout-Setup
CreateAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
Uninstallable=no
CreateUninstallRegKey=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=wizard-output
OutputBaseFilename={#SetupOutput}
SetupIconFile=assets\HNL-Layout.ico
WizardSmallImageFile=assets\HNL-Layout-Small.bmp
WizardStyle=modern
Compression=none
SolidCompression=no
CloseApplications=no
RestartApplications=no
SetupLogging=yes
DisableWelcomePage=no
DisableStartupPrompt=yes

[Files]
; Extracted only to the temporary setup location; Inno never copies DWG/bundle files.
Source: "HNL-Layout-Helper.exe"; Flags: dontcopy nocompression

[Code]
var
  ProgressPage: TOutputMarqueeProgressWizardPage;
  HelperExe: String;
  InstallSucceeded: Boolean;

function InitializeSetup: Boolean;
begin
  // No new silent install interface; original helper still asks explicit confirmation.
  Result := not WizardSilent;
end;

procedure InitializeWizard;
begin
  InstallSucceeded := False;
  WizardForm.WelcomeLabel2.Caption :=
    '{#SetupTargets}' + #13#10#13#10 +
    'Cài bản TEST cho AutoCAD tương thích đã có trên máy.' + #13#10 +
    'Không ghi đè bundle cũ hoặc thay đổi thiết lập bảo mật AutoCAD.' + #13#10#13#10 +
    'Hãy đóng AutoCAD trước khi cài đặt.';
  ProgressPage := CreateOutputMarqueeProgressPage('Cài đặt Layout Manager Pro', 'Kiểm tra và chép bundle TEST');
  // Verify what was physically embedded in the outer EXE before the first Install click.
  ExtractTemporaryFile('HNL-Layout-Helper.exe');
  HelperExe := ExpandConstant('{tmp}\HNL-Layout-Helper.exe');
  if CompareText(GetSHA256OfFile(HelperExe), '{#HelperSha}') <> 0 then
    RaiseException('HNL Layout TEST installer helper checksum mismatch.');
  Log('HNL helper SHA256 verified: {#HelperSha}');
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '{#SetupTargets}' + NewLine + NewLine +
    'Vị trí: thư mục ApplicationPlugins của người dùng hiện tại.' + NewLine +
    'Setup sẽ tự kiểm tra bản AutoCAD và DLL phù hợp.' + NewLine +
    'Danh sách phiên bản đủ điều kiện sẽ được xác nhận trước khi chép.' + NewLine + NewLine +
    'TEST — chưa nghiệm thu trên AutoCAD thực tế.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  NeedsRestart := False;
  if InstallSucceeded then Exit;
  // Keep both the actual Go helper's consent and all original safety checks.
  if CompareText(GetSHA256OfFile(HelperExe), '{#HelperSha}') <> 0 then
  begin
    Result := 'Không khớp mã kiểm tra bộ cài. Không thực hiện cài đặt.';
    Exit;
  end;
  ProgressPage.Show;
  try
    ProgressPage.SetText('Kiểm tra AutoCAD và bộ cài...', 'Chờ xác nhận trong cửa sổ HNL Tool.');
    ProgressPage.Animate;
    if not Exec(HelperExe, '', ExpandConstant('{tmp}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
      Result := 'Không thể chạy bộ cài Layout Manager Pro. Windows error: ' + IntToStr(Code)
    else if Code <> 0 then
      Result := 'Chưa hoàn tất cài đặt. Xem thông báo của HNL Tool và log để biết nguyên nhân.'
    else
    begin
      ProgressPage.SetText('Đã hoàn tất chép bundle TEST.', '');
      InstallSucceeded := True;
    end;
  finally
    ProgressPage.Hide;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and InstallSucceeded then
    WizardForm.FinishedLabel.Caption :=
      'Cài đặt Layout Manager Pro TEST hoàn tất.' + #13#10#13#10 +
      'Mở AutoCAD và gõ LTO. Chưa nghiệm thu runtime; nên thử trên DWG bản sao.' + #13#10 +
      'Không nạp Lisp LTO cũ cùng lúc.';
end;
