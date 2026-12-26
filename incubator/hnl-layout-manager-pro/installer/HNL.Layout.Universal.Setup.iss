; HCF's native Inno Setup modern wizard, using the same HNL logo master.
; Windows Administrator/UAC, native Programs and Features registration.
; Bundle migration and uninstall are handled by checksum-verifying Go helper.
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

#ifdef HnlFixtureDir
  #define AppLocation HnlFixtureDir
  #define SetupAppId "{{93F1D39B-594E-4A12-9B5A-9B2D973D4750}"
#else
  #define AppLocation "{commonpf}\HNL Tool\Layout Manager Pro TEST"
  #define SetupAppId "{{BDA6E1C2-29C7-4388-AD3C-55595EC3F3A0}"
#endif
[Setup]
AppId={#SetupAppId}
AppName={#AppTitle}
AppVersion={#AppVersion}
AppVerName={#AppTitle} {#AppVersion}
AppPublisher={#AppPublisher}
VersionInfoVersion=2.2.3.0
VersionInfoCompany={#AppPublisher}
VersionInfoProductName={#AppTitle}
VersionInfoDescription=HNL Layout Manager Pro TEST Installer
DefaultDirName={#AppLocation}
CreateAppDir=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
UsePreviousAppDir=no
Uninstallable=yes
CreateUninstallRegKey=yes
UninstallDisplayName=HNL Layout Manager Pro TEST
UninstallDisplayIcon={app}\HNL-Layout-Helper.exe
PrivilegesRequired=admin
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
; Native Inno tracks a single protected uninstaller helper, not the user DWG or CAD bundles.
Source: "HNL-Layout-Helper.exe"; Flags: dontcopy nocompression
Source: "HNL-Layout-Helper.exe"; DestDir: "{app}"; Flags: ignoreversion nocompression

[Code]
var
  ProgressPage: TOutputMarqueeProgressWizardPage;
  HelperExe: String;
  InstallSucceeded: Boolean;
  ModePage: TInputOptionWizardPage;
  CadPage: TInputFileWizardPage;
  AutoMode: Boolean;
  CandidateFile, SelectedArgs, PlanText: String;
  PlanAllowed: Boolean;
  ScanCount: Integer;
  CandidateRows: TArrayOfString;

procedure AddRegistryLocation(RootKey: Integer; Source, Series, Key, ValueName: String);
var
  Location: String;
  N: Integer;
begin
  if GetArrayLength(CandidateRows) >= 256 then Exit;
  if RegQueryStringValue(RootKey, Key, ValueName, Location) and (Trim(Location) <> '') then
  begin
    if (Length(Location) > 2048) or (Pos('|', Location) > 0) or
       (Pos(#13, Location) > 0) or (Pos(#10, Location) > 0) then Exit;
    N := GetArrayLength(CandidateRows);
    SetArrayLength(CandidateRows, N + 1);
    CandidateRows[N] := 'Registry ' + Source + ' ' + ValueName + '|' + Series + '|' + Location;
  end;
end;

procedure ScanAutodeskRoot(RootKey: Integer; Source: String);
var
  SeriesKeys, ProductKeys: TArrayOfString;
  Base, Release, Product: String;
  I, J: Integer;
begin
  Base := 'SOFTWARE\Autodesk\AutoCAD';
  if not RegGetSubkeyNames(RootKey, Base, SeriesKeys) then Exit;
  for I := 0 to GetArrayLength(SeriesKeys) - 1 do
  begin
    Release := SeriesKeys[I];
    if Pos('|' + Release + '|', '|R19.0|R19.1|R20.0|R20.1|R21.0|R22.0|R23.0|R23.1|R24.0|R24.1|R24.2|R24.3|R25.0|R25.1|R26.0|') = 0 then Continue;
    if RegGetSubkeyNames(RootKey, Base + '\' + Release, ProductKeys) then
      for J := 0 to GetArrayLength(ProductKeys) - 1 do
      begin
        if Pos('ACAD-', Uppercase(ProductKeys[J])) <> 1 then Continue;
        Product := Base + '\' + Release + '\' + ProductKeys[J];
        AddRegistryLocation(RootKey, Source, Release, Product, 'AcadLocation');
        AddRegistryLocation(RootKey, Source, Release, Product, 'InstallLocation');
      end;
  end;
end;

function InitializeSetup: Boolean;
begin
  // No new silent install interface; original helper still asks explicit confirmation.
  Result := not WizardSilent;
end;

procedure InitializeWizard;
begin
  InstallSucceeded := False;
  WizardForm.ReadyMemo.WordWrap := True;
  WizardForm.ReadyMemo.ScrollBars := ssVertical;
  WizardForm.WelcomeLabel2.Caption :=
    '{#SetupTargets}' + #13#10#13#10 +
    'Cài trong Program Files (Administrator), đăng ký gỡ cài trong Windows.' + #13#10 +
    'Không xóa bundle lạ. Bản TEST hợp lệ được sao lưu trước khi cập nhật.' + #13#10#13#10 +
    'Hãy đóng AutoCAD trước khi cài đặt.';
  ProgressPage := CreateOutputMarqueeProgressPage('Cài đặt Layout Manager Pro', 'Kiểm tra và chép bundle TEST');
  // Verify what was physically embedded in the outer EXE before the first Install click.
  ExtractTemporaryFile('HNL-Layout-Helper.exe');
  HelperExe := ExpandConstant('{tmp}\HNL-Layout-Helper.exe');
  if CompareText(GetSHA256OfFile(HelperExe), '{#HelperSha}') <> 0 then
    RaiseException('HNL Layout TEST installer helper checksum mismatch.');
  Log('HNL helper SHA256 verified: {#HelperSha}');
  ModePage := CreateInputOptionPage(wpWelcome, 'Cách cài AutoCAD', 'Chọn tự động hoặc thủ công',
    'Khuyến nghị Tự động: cài tất cả AutoCAD phù hợp đã phát hiện. Không cần chọn file acad.exe.', True, False);
  ModePage.Add('Tự động (khuyến nghị)');
  ModePage.Add('Chọn AutoCAD bằng file acad.exe');
  ModePage.Values[0] := True;
  AutoMode := True;
  CadPage := CreateInputFilePage(ModePage.ID, 'Chọn AutoCAD thủ công', 'Chọn đúng file acad.exe',
    'Dùng khi dò tự động không tìm được hoặc chỉ muốn cài một phiên bản.');
  CadPage.Add('AutoCAD (tùy chọn):', 'AutoCAD (acad.exe)|acad.exe|Tất cả tệp EXE|*.exe', '.exe');
  CandidateFile := ExpandConstant('{tmp}\HNL-Layout-Candidates.txt');
  SetArrayLength(CandidateRows, 0);
  ScanAutodeskRoot(HKLM64, 'HKLM64');
  ScanAutodeskRoot(HKCU64, 'HKCU64');
  ScanAutodeskRoot(HKLM32, 'HKLM32');
  ScanAutodeskRoot(HKCU32, 'HKCU32');
  if not SaveStringsToUTF8File(CandidateFile, CandidateRows, False) then
    RaiseException('Không thể ghi danh sách dò AutoCAD trong thư mục cài đặt tạm.');
  PlanAllowed := False;
  ScanCount := 0;
end;

procedure ScanPlan(Manual: String);
var
  ReportPath: String;
  Lines: TArrayOfString;
  Code, I: Integer;
begin
  SelectedArgs := '--candidates ' + AddQuotes(CandidateFile);
  if Manual <> '' then SelectedArgs := SelectedArgs + ' --acad ' + AddQuotes(Manual);
  ScanCount := ScanCount + 1;
  ReportPath := ExpandConstant('{tmp}\HNL-Layout-Plan-') + IntToStr(ScanCount) + '.txt';
  PlanAllowed := False;
  PlanText := 'Chưa xác minh được AutoCAD. Quay lại Browse chọn acad.exe.';
  if CompareText(GetSHA256OfFile(HelperExe), '{#HelperSha}') <> 0 then
  begin
    PlanText := 'Checksum của bộ cài không đúng.';
    Exit;
  end;
  if Exec(HelperExe, SelectedArgs + ' --inspect-report ' + AddQuotes(ReportPath),
       ExpandConstant('{tmp}'), SW_HIDE, ewWaitUntilTerminated, Code) then
  begin
    PlanAllowed := Code = 0;
    if LoadStringsFromFile(ReportPath, Lines) then
    begin
      PlanText := '';
      for I := 0 to GetArrayLength(Lines) - 1 do
        PlanText := PlanText + Lines[I] + #13#10;
    end;
  end;
  if not PlanAllowed then PlanText := PlanText + #13#10 +
    'Đọc lý do ở trên. Bấm Back để thử Tự động lại hoặc chọn file acad.exe thủ công.';

end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  // The automatic path goes straight to Ready (including a readable reason if
  // detection fails). Back lets the user deliberately choose manual Browse.
  Result := (PageID = CadPage.ID) and AutoMode;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var Manual: String;
begin
  Result := True;
  if CurPageID = ModePage.ID then
  begin
    AutoMode := ModePage.Values[0];
    PlanAllowed := False;
    if AutoMode then ScanPlan('');
    Exit;
  end;
  if CurPageID <> CadPage.ID then Exit;
  Manual := Trim(CadPage.Values[0]);
  if (Pos('"', Manual) > 0) or (Pos(#13, Manual) > 0) or (Pos(#10, Manual) > 0) then
  begin
    MsgBox('Đường dẫn AutoCAD không hợp lệ.', mbError, MB_OK);
    Result := False;
    Exit;
  end;
  if (Manual <> '') and DirExists(Manual) then
    Manual := AddBackslash(Manual) + 'acad.exe';
  if Manual = '' then
  begin
    MsgBox('Chọn file acad.exe hoặc bấm Back để chuyển sang Tự động.', mbInformation, MB_OK);
    Result := False;
    Exit;
  end;
  ScanPlan(Manual);
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '{#SetupTargets}' + NewLine + NewLine + PlanText + NewLine +
    'Vị trí: Program Files\Autodesk\ApplicationPlugins. Không chỉnh bảo mật CAD.' + NewLine +
    'Chỉ chuyển bundle TEST đã biết của tài khoản Windows hiện tại; không đụng hồ sơ khác.' + NewLine +
    'TEST — chưa nghiệm thu trên AutoCAD thực tế.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  NeedsRestart := False;
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{#AppLocation}')) <> 0 then
  begin
    Result := 'Vị trí cài không đúng. Không thực hiện cài đặt.';
    Exit;
  end;
  if InstallSucceeded then Exit;
  if not PlanAllowed then
  begin
    Result := 'Chưa có AutoCAD hợp lệ. Quay lại bước chọn AutoCAD.';
    Exit;
  end;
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
    if not Exec(HelperExe, SelectedArgs, ExpandConstant('{tmp}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) then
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
  if (CurPageID = CadPage.ID) or (CurPageID = ModePage.ID) then WizardForm.NextButton.Enabled := True;
  if CurPageID = wpReady then WizardForm.NextButton.Enabled := PlanAllowed;
  if (CurPageID = wpFinished) and InstallSucceeded then
    WizardForm.FinishedLabel.Caption :=
      'Cài đặt Layout Manager Pro TEST hoàn tất.' + #13#10#13#10 +
      'Mở lại AutoCAD và gõ LTO hoặc LMP. Chưa nghiệm thu runtime; thử trên DWG bản sao.' + #13#10 +
      'Không nạp Lisp LTO cũ cùng lúc.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var P: String; Code: Integer;
begin
  if CurUninstallStep <> usUninstall then Exit;
  P := ExpandConstant('{app}\HNL-Layout-Helper.exe');
  if not FileExists(P) or (CompareText(GetSHA256OfFile(P), '{#HelperSha}') <> 0) then
  begin
    MsgBox('Không xác minh được helper gỡ cài. Giữ nguyên bundle và đăng ký Windows.', mbError, MB_OK);
    Abort;
  end;
  if not Exec(P, '--uninstall', ExpandConstant('{app}'), SW_SHOWNORMAL, ewWaitUntilTerminated, Code) or (Code <> 0) then
  begin
    MsgBox('Gỡ cài chưa hoàn tất. Không xóa đăng ký và file hệ thống.', mbError, MB_OK);
    Abort;
  end;
end;
