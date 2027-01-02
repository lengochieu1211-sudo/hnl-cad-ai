#ifdef NativeOnly
#define AppTitle "HNL Geometry Properties Pro C# NATIVE TEST"
#else
#define AppTitle "HNL Geometry Properties Pro TEST"
#endif
#define AppVer "0.1.66"
#ifndef SetupOutput
#define SetupOutput "HNL_Geometry_Properties_Pro_0.1.66_TEST_Setup_x64"
#endif
#ifndef BuildStamp
#define BuildStamp "--/--/---- --:--"
#endif
[Setup]
AppId={{BB12D193-AB77-458B-8C97-EA30C01C5DA6}
AppName={#AppTitle}
AppVersion={#AppVer}
AppPublisher=HNL Tool
VersionInfoVersion=0.1.66.0
#ifdef NativeOnly
VersionInfoDescription=HGP C# NATIVE TEST • {#BuildStamp}
#else
VersionInfoDescription=HNL Geometry Properties Pro TEST • {#BuildStamp}
#endif
DefaultDirName={commonpf}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle
DisableDirPage=yes
UsePreviousAppDir=no
UsePreviousTasks=no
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
Name: "cad25net10"; Description: "AutoCAD 2025 Update 1.4 trở lên – .NET 10"; GroupDescription: "Phiên bản .NET theo bản cập nhật AutoCAD (đã tự nhận diện nếu xác minh được):"; Flags: unchecked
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
Source: "..\scripts\HGP-Diagnose-Install.ps1"; DestDir: "{app}\Tools"; Flags: ignoreversion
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
var RuntimeResolved, Runtime25, Runtime26, DefaultsApplied: Boolean;
function Selected25: Boolean;
begin if RuntimeResolved then Result := Runtime25 else Result := WizardIsTaskSelected('cad25net10'); end;
function Selected26: Boolean;
begin if RuntimeResolved then Result := Runtime26 else Result := WizardIsTaskSelected('cad26net10'); end;
function Is88: Boolean;
begin Result := not Selected25 and not Selected26; end;
function Is108: Boolean;
begin Result := Selected25 and not Selected26; end;
function Is810: Boolean;
begin Result := not Selected25 and Selected26; end;
function Is1010: Boolean;
begin Result := Selected25 and Selected26; end;
function AcadRunning: Boolean;
var Code: Integer;
begin
  Result := True;
  if Exec(ExpandConstant('{cmd}'), '/C tasklist /FI "IMAGENAME eq acad.exe" | find /I "acad.exe" >nul', '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := (Code = 0) or (Code > 1);
end;

var
  CadSummary: String;
  CadState: array[0..14] of Integer; // 0 absent, 8/.NET8, 10/.NET10, 1 other confirmed, -1 unresolved/mixed
  CadRegistry: array[0..14] of Boolean;
  CadFound: array[0..14] of Boolean;
  CadUnreadable: array[0..14] of Boolean;
  ExplicitTasks: Boolean;

function ReleaseFor(Year: Integer): String;
begin
  case Year of
    2013: Result := 'R19.0';
    2014: Result := 'R19.1';
    2015: Result := 'R20.0';
    2016: Result := 'R20.1';
    2017: Result := 'R21.0';
    2018: Result := 'R22.0';
    2019: Result := 'R23.0';
    2020: Result := 'R23.1';
    2021: Result := 'R24.0';
    2022: Result := 'R24.1';
    2023: Result := 'R24.2';
    2024: Result := 'R24.3';
    2025: Result := 'R25.0';
    2026: Result := 'R25.1';
    2027: Result := 'R26.0';
  else Result := '';
  end;
end;

function ExplicitTaskParameter: Boolean;
var I: Integer; Arg: String;
begin
  Result := False;
  for I := 1 to ParamCount do begin
    Arg := Uppercase(ParamStr(I));
    if (Pos('/TASKS=',Arg)=1) or (Pos('/MERGETASKS=',Arg)=1) then begin Result := True; exit; end;
  end;
end;

procedure InspectAcad(Year: Integer; ExePath: String; Seen: TStringList);
var MS, LS: Cardinal; Release, Version, Runtime: String; Build, State, I, J: Integer;
begin
  I := Year - 2013;
  // Registry can contain stale or untrusted paths; never inspect UNC/device paths.
  if Length(ExePath)<3 then exit;
  if (ExePath[2]<>':') or (ExePath[3]<>'\') then exit;
  if not FileExists(ExePath) then exit;
  for J := 0 to Seen.Count-1 do if CompareText(Seen[J],ExePath)=0 then exit;
  Seen.Add(ExePath);
  if not GetVersionNumbers(ExePath,MS,LS) then begin
    CadUnreadable[I] := True;
    Log('HGP CAD executable has no readable version: '+ExePath);
    exit;
  end;
  Release := 'R'+IntToStr(MS div 65536)+'.'+IntToStr(MS mod 65536);
  Build := LS div 65536;
  Version := IntToStr(MS div 65536)+'.'+IntToStr(MS mod 65536)+'.'+IntToStr(Build)+'.'+IntToStr(LS mod 65536);
  if (Release<>ReleaseFor(Year)) or (((Year=2025) or (Year=2026)) and (Build=0)) then begin
    CadUnreadable[I] := True;
    Log('HGP registry release mismatch: '+ExePath+' '+Version+' expected '+ReleaseFor(Year));
    exit;
  end;
  CadFound[I] := True;
  State := 1; Runtime := '';
  if (Year=2025) or (Year=2026) then begin
    State := 8;
    if ((Year=2025) and (Build>=189)) or ((Year=2026) and (Build>=179)) then State := 10;
    Runtime := ' – .NET '+IntToStr(State);
  end;
  if CadState[I]=0 then CadState[I] := State
  else if CadState[I]<>State then CadState[I] := -1;
  CadSummary := CadSummary+'AutoCAD '+IntToStr(Year)+'  ('+Version+')'+Runtime+#13#10+'  '+ExePath+#13#10;
  Log('HGP verified AutoCAD '+IntToStr(Year)+' '+Version+Runtime+' at '+ExePath);
end;

procedure ScanRegistry(Year: Integer; RootKey: Integer; Seen: TStringList);
var BaseKey, ProductKey, Location: String; Names: TArrayOfString; I: Integer;
begin
  BaseKey := 'SOFTWARE\Autodesk\AutoCAD\'+ReleaseFor(Year);
  if not RegKeyExists(RootKey,BaseKey) then exit;
  CadRegistry[Year-2013] := True;
  if not RegGetSubkeyNames(RootKey,BaseKey,Names) then exit;
  for I := 0 to GetArrayLength(Names)-1 do begin
    ProductKey := BaseKey+'\'+Names[I];
    if RegQueryStringValue(RootKey,ProductKey,'AcadLocation',Location) and (Trim(Location)<>'') then
      InspectAcad(Year,AddBackslash(Trim(Location))+'acad.exe',Seen);
    if RegQueryStringValue(RootKey,ProductKey,'InstallLocation',Location) and (Trim(Location)<>'') then
      InspectAcad(Year,AddBackslash(Trim(Location))+'acad.exe',Seen);
  end;
end;

procedure DetectCad;
var Year,I: Integer; Seen: TStringList;
begin
  CadSummary := '';
  for Year := 2013 to 2027 do begin
    I := Year-2013;
    Seen := TStringList.Create;
    try
      ScanRegistry(Year,HKLM64,Seen); ScanRegistry(Year,HKCU64,Seen);
      ScanRegistry(Year,HKLM32,Seen); ScanRegistry(Year,HKCU32,Seen);
      InspectAcad(Year,ExpandConstant('{commonpf}\Autodesk\AutoCAD ')+IntToStr(Year)+'\acad.exe',Seen);
      if CadUnreadable[I] or (CadRegistry[I] and not CadFound[I]) then begin
        CadState[I] := -1;
        CadSummary := CadSummary+'AutoCAD '+IntToStr(Year)+': dấu cài đặt chưa xác minh được acad.exe / phiên bản.'+#13#10;
      end;
      if CadState[I]=-1 then
        CadSummary := CadSummary+'  Cần kiểm tra thủ công; không tự phỏng đoán phiên bản .NET.'+#13#10;
    finally Seen.Free; end;
  end;
  if CadSummary='' then CadSummary := 'Chưa phát hiện AutoCAD 2013–2027 có thể xác minh. Có thể cài trước plugin.';
  Log('HGP CAD detection summary: '+CadSummary);
end;

function RuntimeChoiceSummary: String;
begin
  Result := 'AutoCAD 2025: .NET ';
  if Selected25 then Result := Result+'10' else Result := Result+'8';
  Result := Result+#13#10+'AutoCAD 2026: .NET ';
  if Selected26 then Result := Result+'10' else Result := Result+'8';
end;

function RuntimeChoiceNeedsReview: Boolean;
begin
  Result :=
    (CadState[12]=-1) or (CadState[13]=-1) or
    ((CadState[12]=8) and Selected25) or
    ((CadState[12]=10) and not Selected25) or
    ((CadState[13]=8) and Selected26) or
    ((CadState[13]=10) and not Selected26);
end;

procedure SetDetectedTasks;
var Tasks: String;
begin
  if ExplicitTasks then exit;
  if CadState[12]=10 then Tasks := 'cad25net10' else Tasks := '!cad25net10';
  if CadState[13]=10 then Tasks := Tasks+',cad26net10' else Tasks := Tasks+',!cad26net10';
  WizardSelectTasks(Tasks);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID=wpSelectTasks) and not DefaultsApplied then begin
    DefaultsApplied := True; SetDetectedTasks;
  end;
end;


var HgpInstallSummary: String;

function ManifestValue(Text, AttributeName: String): String;
var StartAt, EndAt: Integer; Tail: String;
begin
  Result := '';
  StartAt := Pos(AttributeName+'="',Text);
  if StartAt=0 then exit;
  Tail := Copy(Text,StartAt+Length(AttributeName)+2,Length(Text));
  EndAt := Pos('"',Tail);
  if EndAt>0 then Result := Copy(Tail,1,EndAt-1);
end;

procedure ScanHgpBundles(Root: String; Seen: TStringList);
var Rec: TFindRec; Bundle, Manifest, Text, Version, BuildLabel, Kind: String; Raw: AnsiString; I: Integer; Duplicate: Boolean;
begin
  if not DirExists(Root) then exit;
  if FindFirst(AddBackslash(Root)+'*.bundle',Rec) then try
    repeat
      if ((Rec.Attributes and $10)<>0) and ((Rec.Attributes and $400)=0) then begin
        Bundle := AddBackslash(Root)+Rec.Name;
        Manifest := AddBackslash(Bundle)+'PackageContents.xml';
        Duplicate := False;
        for I := 0 to Seen.Count-1 do if CompareText(Seen[I],Bundle)=0 then Duplicate := True;
        if not Duplicate and FileExists(Manifest) and LoadStringFromFile(Manifest,Raw) and (Length(Raw)<1024*1024) then begin
          Seen.Add(Bundle); Text := Raw;
          // All three identifiers required. Never classify unknown third-party manifests by a vague name.
          if (CompareText(ManifestValue(Text,'ProductCode'),'{F041FA9B-7C10-4B4C-B7E6-2579C37DD604}')=0) and
             (CompareText(ManifestValue(Text,'UpgradeCode'),'{8821B0C1-379B-45CB-BAC4-A5B71E746E9E}')=0) and
             (Pos('HNL.HGP.AutoCAD.dll',Text)>0) then begin
            Version := ManifestValue(Text,'AppVersion'); BuildLabel := ManifestValue(Text,'AppDescription');
            if CompareText(Bundle,ExpandConstant('{commonpf}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'))=0 then Kind := 'Đích cập nhật HGP' else Kind := 'Bản HGP khác – kiểm tra';
            HgpInstallSummary := HgpInstallSummary+Kind+' '+Version+#13#10+'  '+BuildLabel+#13#10+'  '+Bundle+#13#10;
            Log('HGP verified owned manifest '+Version+' at '+Bundle);
          end;
        end;
      end;
    until not FindNext(Rec);
  finally FindClose(Rec); end;
end;

procedure ScanHgpDemandLoad(Year,RootKey: Integer);
var Base, Apps, Loader, Key, Version: String; Products, Entries: TArrayOfString; I,J: Integer;
begin
  Base := 'SOFTWARE\Autodesk\AutoCAD\'+ReleaseFor(Year);
  if not RegGetSubkeyNames(RootKey,Base,Products) then exit;
  for I := 0 to GetArrayLength(Products)-1 do begin
    Apps := Base+'\'+Products[I]+'\Applications';
    if RegGetSubkeyNames(RootKey,Apps,Entries) then
      for J := 0 to GetArrayLength(Entries)-1 do begin
        Key := Apps+'\'+Entries[J];
        if RegQueryStringValue(RootKey,Key,'LOADER',Loader) then begin
          Loader := Trim(Loader);
          if Length(Loader)>1 then if (Loader[1]='"') and (Loader[Length(Loader)]='"') then Loader := Copy(Loader,2,Length(Loader)-2);
          if CompareText(ExtractFileName(Loader),'HNL.HGP.AutoCAD.dll')=0 then begin
          Version := '';
          if Length(Loader)>2 then
            if (Loader[2]=':') and (Loader[3]='\') then
              if FileExists(Loader) then GetVersionNumbersString(Loader,Version);
          HgpInstallSummary := HgpInstallSummary+'HGP demand-load AutoCAD '+IntToStr(Year)+'  '+Version+#13#10+'  '+Loader+#13#10;
          Log('HGP demand-load candidate registry '+IntToStr(RootKey)+' '+Key+' -> '+Loader+' '+Version);
          end;
        end;
      end;
  end;
end;

procedure DetectHgpInstalls;
var Seen: TStringList; Year: Integer;
begin
  HgpInstallSummary := '';
  Seen := TStringList.Create;
  try
    ScanHgpBundles(ExpandConstant('{commonpf}\Autodesk\ApplicationPlugins'),Seen);
    ScanHgpBundles(ExpandConstant('{commonappdata}\Autodesk\ApplicationPlugins'),Seen);
    ScanHgpBundles(ExpandConstant('{userappdata}\Autodesk\ApplicationPlugins'),Seen);
    ScanHgpBundles(ExpandConstant('{localappdata}\Autodesk\ApplicationPlugins'),Seen);
  finally Seen.Free; end;
  for Year := 2013 to 2027 do begin
    ScanHgpDemandLoad(Year,HKLM64); ScanHgpDemandLoad(Year,HKCU64);
    ScanHgpDemandLoad(Year,HKLM32); ScanHgpDemandLoad(Year,HKCU32);
  end;
  if HgpInstallSummary='' then HgpInstallSummary := 'Không tìm thấy manifest HGP cũ hoặc đăng ký demand-load đã nhận diện.';
  Log('HGP installation scan: '+HgpInstallSummary);
end;

procedure InitializeWizard;
var Page: TWizardPage; Memo: TMemo;
begin
  DetectCad; DetectHgpInstalls;
  ExplicitTasks := ExplicitTaskParameter;
  SetDetectedTasks;
  Page := CreateCustomPage(wpWelcome,'AutoCAD trên máy','Nhận diện phiên bản cài đặt. Kiểm tra trước khi tiếp tục.');
  Memo := TMemo.Create(Page);
  Memo.Parent := Page.Surface; Memo.Width := Page.SurfaceWidth; Memo.Height := Page.SurfaceHeight;
  Memo.ReadOnly := True; Memo.ScrollBars := ssVertical; Memo.WordWrap := True;
  Memo.Text := CadSummary+#13#10+'Kiểm tra HGP đang cài:'+#13#10+HgpInstallSummary+#13#10+'Không tự xóa hoặc di chuyển các bản khác.'+#13#10+'HGP cài bộ plugin 2013–2027. AutoCAD 2025/2026 dùng đúng phiên bản .NET theo bản cập nhật. Có thể điều chỉnh ở bước tiếp theo.';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Msg: String;
begin
  Result := '';
  if AcadRunning then begin Result := 'Đóng toàn bộ AutoCAD trước khi tiếp tục cài HGP.'; exit; end;
  // The silent wizard skips task page initialization. Resolve the automatic selection
  // from measured state, never depend on a hidden checkbox being retained.
  RuntimeResolved := False;
  if WizardSilent and not ExplicitTasks then begin
    Runtime25 := CadState[12]=10; Runtime26 := CadState[13]=10;
  end else begin Runtime25 := WizardIsTaskSelected('cad25net10'); Runtime26 := WizardIsTaskSelected('cad26net10'); end;
  RuntimeResolved := True;
  Log('HGP runtime choice: '+RuntimeChoiceSummary+' states='+IntToStr(CadState[12])+','+IntToStr(CadState[13]));
  if RuntimeChoiceNeedsReview then begin
    Msg := 'Có bản AutoCAD chưa xác minh được hoặc .NET được chọn khác bản nhận diện.'+#13#10+
      RuntimeChoiceSummary+#13#10+#13#10+
      'Cùng một đời AutoCAD chỉ dùng một bộ .NET trong manifest. Kiểm tra About của AutoCAD; không mở bản không tương thích. Tiếp tục theo lựa chọn này?';
    if WizardSilent then begin
      if not ExplicitTasks then Result := 'Cần chỉ định /TASKS hoặc kiểm tra bản cập nhật AutoCAD 2025/2026.';
    end else if MsgBox(Msg,mbConfirmation,MB_YESNO)<>IDYES then Result := 'Hãy quay lại chọn đúng phiên bản .NET.';
  end;
end;

procedure VerifyInstalledFile(Path,Hash: String);
begin
  if not FileExists(Path) then RaiseException('HGP: thiếu tệp đã cài '+Path);
  if CompareText(GetSHA256OfFile(Path),Hash)<>0 then RaiseException('HGP: SHA256 tệp đã cài không khớp '+Path);
  Log('HGP verified installed SHA256: '+Path);
end;

#include "..\artifacts\installer-verify.iss"

procedure CurStepChanged(CurStep: TSetupStep);
var Other, Warning: String;
begin
  if CurStep<>ssPostInstall then exit;
  VerifyInstalledPayload;
  Warning := '';
  Other := ExpandConstant('{userappdata}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle');
  if FileExists(AddBackslash(Other)+'PackageContents.xml') then Warning := Warning+#13#10+'Phát hiện bản HGP khác: '+Other;
  Other := ExpandConstant('{localappdata}\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle');
  if FileExists(AddBackslash(Other)+'PackageContents.xml') then Warning := Warning+#13#10+'Phát hiện bản HGP khác: '+Other;
  if Warning<>'' then Warning := Warning+#13#10+'Kiểm tra đường dẫn DLL đang nạp nếu AutoCAD hiển thị phiên bản cũ. Không tự xóa bản khác.';
  Log('HGP {#AppVer} • {#BuildStamp}: manifest và 11 DLL đã xác minh SHA256. '+RuntimeChoiceSummary+Warning);
  if not WizardSilent then
    MsgBox('Cài đặt HGP {#AppVer} TEST hoàn tất.'+#13#10+'Ngày cập nhật: {#BuildStamp}'+#13#10+
      'Manifest và 11 DLL đã xác minh SHA256.'+#13#10+RuntimeChoiceSummary+#13#10+
      'Mở lại AutoCAD, gõ HGP.'+Warning,mbInformation,MB_OK);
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
