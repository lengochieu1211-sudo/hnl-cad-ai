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
  CadPage: TInputFileWizardPage;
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
    'Cài bản TEST cho AutoCAD tương thích đã có trên máy.' + #13#10 +
    'Không xóa bundle lạ. Bản TEST hợp lệ được sao lưu trước khi cập nhật.' + #13#10#13#10 +
    'Hãy đóng AutoCAD trước khi cài đặt.';
  ProgressPage := CreateOutputMarqueeProgressPage('Cài đặt Layout Manager Pro', 'Kiểm tra và chép bundle TEST');
  // Verify what was physically embedded in the outer EXE before the first Install click.
  ExtractTemporaryFile('HNL-Layout-Helper.exe');
  HelperExe := ExpandConstant('{tmp}\HNL-Layout-Helper.exe');
  if CompareText(GetSHA256OfFile(HelperExe), '{#HelperSha}') <> 0 then
    RaiseException('HNL Layout TEST installer helper checksum mismatch.');
  Log('HNL helper SHA256 verified: {#HelperSha}');
  CadPage := CreateInputFilePage(wpWelcome, 'Chọn AutoCAD', 'Tự tìm hoặc chọn đúng file acad.exe',
    'Để trống để dò Registry và thư mục chuẩn. Nếu cài ở ổ khác, bấm Browse chọn acad.exe.');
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

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Manual, ReportPath: String;
  Lines: TArrayOfString;
  Code, I: Integer;
begin
  Result := True;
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
    'Bấm Back để chọn lại AutoCAD hoặc đóng AutoCAD đang chạy rồi dò lại.';

end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '{#SetupTargets}' + NewLine + NewLine + PlanText + NewLine +
    'Vị trí: ApplicationPlugins của người dùng hiện tại. Không thay đổi bảo mật CAD.' + NewLine +
    'TEST — chưa nghiệm thu trên AutoCAD thực tế.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  NeedsRestart := False;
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
  if CurPageID = CadPage.ID then WizardForm.NextButton.Enabled := True;
  if CurPageID = wpReady then WizardForm.NextButton.Enabled := PlanAllowed;
  if (CurPageID = wpFinished) and InstallSucceeded then
    WizardForm.FinishedLabel.Caption :=
      'Cài đặt Layout Manager Pro TEST hoàn tất.' + #13#10#13#10 +
      'Mở AutoCAD và gõ LTO. Chưa nghiệm thu runtime; nên thử trên DWG bản sao.' + #13#10 +
      'Không nạp Lisp LTO cũ cùng lúc.';
end;
