#define AppName "HNL Tool - PDF Manager TEST"
[Setup]
AppId={{104E596D-77B9-4DED-A299-E3994C1F6246}
AppName={#AppName}
AppVersion=1.0 TEST
AppPublisher=HNL Tool
DefaultDirName={commonpf64}\HNL Tool\PDF Manager TEST
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
SetupIconFile=..\installer\assets\HNL-Layout.ico
UninstallDisplayIcon={app}\HNL-PDF-Manager.exe
OutputDir=release
OutputBaseFilename=HNL_PDF_Manager_Setup_TEST
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
[Files]
Source: "dist\HNL-PDF-Manager.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "notices\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{commonprograms}\HNL Tool\PDF Manager TEST"; Filename: "{app}\HNL-PDF-Manager.exe"
