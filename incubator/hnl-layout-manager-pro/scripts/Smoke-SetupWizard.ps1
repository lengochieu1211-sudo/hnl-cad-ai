param(
  [Parameter(Mandatory=$true)][string]$Setup,
  [Parameter(Mandatory=$true)][string]$Evidence,
  [switch]$FixturePages
)
$ErrorActionPreference='Stop'
if($env:CI -ne 'true'){throw 'Run only on isolated CI; no installation on user PCs.'}
Add-Type -AssemblyName System.Drawing,System.Windows.Forms
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Collections.Generic;
using System.Runtime.InteropServices;
public static class HnlWizardSmoke {
 delegate bool EnumProc(IntPtr h, IntPtr l);
 [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l);
 [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, EnumProc p, IntPtr l);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
 [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
 [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
 [DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=CharSet.Unicode)] static extern IntPtr SetTextMessage(IntPtr h,uint msg,IntPtr w,string text);
 [DllImport("user32.dll",EntryPoint="SendMessageW",CharSet=CharSet.Unicode)] static extern IntPtr GetTextMessage(IntPtr h,uint msg,IntPtr w,StringBuilder text);
 [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr IntMessage(IntPtr h,uint msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out RECT r);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public struct RECT {public int Left,Top,Right,Bottom;}
 public static string Text(IntPtr h) { var b=new StringBuilder(1024); GetWindowText(h,b,b.Capacity); return b.ToString(); }
 public static string Class(IntPtr h) { var b=new StringBuilder(256); GetClassName(h,b,b.Capacity); return b.ToString(); }
 public static IntPtr Wizard() { IntPtr result=IntPtr.Zero; EnumWindows((h,l)=>{if(IsWindowVisible(h)&&Class(h)=="TWizardForm" && Text(h).Contains("HNL Layout Manager Pro")){result=h;return false;}return true;},IntPtr.Zero);return result;}
 public static IntPtr Button(IntPtr parent,string label) {return AnyButton(parent,label,false);}
 public static IntPtr AnyButton(IntPtr parent,string label,bool allowDisabled) { IntPtr result=IntPtr.Zero;EnumChildWindows(parent,(h,l)=>{if(IsWindowVisible(h)&&(allowDisabled||IsWindowEnabled(h))&&Text(h).Replace("&","").Trim().TrimEnd('>').Trim().Equals(label,StringComparison.OrdinalIgnoreCase)&&Class(h).Contains("Button")){result=h;return false;}return true;},IntPtr.Zero);return result; }
 public static void SetInput(IntPtr parent,string value) {
   bool applied=false;var classes=new List<string>();
   EnumChildWindows(parent,(h,l)=>{
     if(!IsWindowVisible(h)||!IsWindowEnabled(h))return true;
     classes.Add(Class(h));
     if(!Class(h).Contains("Edit"))return true;
     // SetWindowText cannot set an edit control owned by another process.
     // Standard system WM_SETTEXT / WM_GETTEXT are cross-process marshalled.
     SetTextMessage(h,0x000C,IntPtr.Zero,value);
     var actual=new StringBuilder(32768);
     GetTextMessage(h,0x000D,(IntPtr)actual.Capacity,actual);
     if(actual.ToString()==value){applied=true;return false;}
     return true;
   },IntPtr.Zero);
   if(!applied)throw new Exception("Manual AutoCAD input not set by WM_SETTEXT: "+String.Join(",",classes.ToArray()));
 }
 public static void ChooseManual(IntPtr parent){
   IntPtr radio=Button(parent,"Chọn AutoCAD bằng file acad.exe");
   if(radio!=IntPtr.Zero){Click(radio);return;}
   IntPtr list=IntPtr.Zero;
   EnumChildWindows(parent,(h,l)=>{if(IsWindowVisible(h)&&IsWindowEnabled(h)&&Class(h).Contains("CheckListBox")){list=h;return false;}return true;},IntPtr.Zero);
   if(list==IntPtr.Zero)throw new Exception("Mode option list not found");
   int h0=IntMessage(list,0x01A1,IntPtr.Zero,IntPtr.Zero).ToInt32(),h1=IntMessage(list,0x01A1,(IntPtr)1,IntPtr.Zero).ToInt32();
   if(h0<=0||h1<=0||h0>100||h1>100)throw new Exception("Mode row geometry unavailable");
   IntPtr xy=(IntPtr)(((h0+h1/2)<<16)|9);
   PostMessage(list,0x0201,(IntPtr)1,xy);
   PostMessage(list,0x0202,IntPtr.Zero,xy);
   System.Threading.Thread.Sleep(180);
 }
 public static bool HasReadyText(IntPtr parent,string value) {
   bool found=false;
   EnumChildWindows(parent,(h,l)=>{
     if(!IsWindowVisible(h)||!(Class(h).Contains("Memo")||Class(h).Contains("RichEdit")))return true;
     var b=new StringBuilder(32768);GetTextMessage(h,0x000D,(IntPtr)b.Capacity,b);
     if(b.ToString().Contains(value)){found=true;return false;}return true;
   },IntPtr.Zero);
   return found;
 }
 public static void Click(IntPtr h){if(h==IntPtr.Zero)throw new Exception("button missing");PostMessage(h,0xF5,IntPtr.Zero,IntPtr.Zero);}
 public static void Close(IntPtr h){PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);}
}
'@
New-Item -ItemType Directory -Force -Path $Evidence | Out-Null
$Evidence=(Resolve-Path $Evidence).Path
function Wait-Wizard {
  for($i=0;$i -lt 50;$i++){
    $h=[HnlWizardSmoke]::Wizard()
    if($h -ne [IntPtr]::Zero){return $h}
    Start-Sleep -Milliseconds 200
  }
  throw 'Native setup wizard did not appear'
}
function Wait-Button($h,[string]$label) {
  for($i=0;$i -lt 50;$i++){
    $b=[HnlWizardSmoke]::Button($h,$label)
    if($b -ne [IntPtr]::Zero){return $b}
    Start-Sleep -Milliseconds 150
  }
  throw "Expected wizard button not found: $label"
}
function Wait-ManualInput($h,[string]$value) {
  # Posting Next is asynchronous; the previous mode page can still expose
  # its Next button. Wait for the actual file edit, not for a button label.
  for($i=0;$i -lt 40;$i++){
    try { [HnlWizardSmoke]::SetInput($h,$value); return }
    catch { Start-Sleep -Milliseconds 200 }
  }
  throw 'Manual file edit did not become available after mode selection'
}
function Capture($h,[string]$name) {
  [void][HnlWizardSmoke]::SetForegroundWindow($h)
  Start-Sleep -Milliseconds 200
  $r=New-Object HnlWizardSmoke+RECT
  if(-not [HnlWizardSmoke]::GetWindowRect($h,[ref]$r)){throw 'Cannot inspect actual setup window'}
  $w=$r.Right-$r.Left;$height=$r.Bottom-$r.Top
  if($w -lt 350 -or $height -lt 220){throw 'Wizard geometry invalid'}
  $bmp=[System.Drawing.Bitmap]::new($w,$height)
  $g=[System.Drawing.Graphics]::FromImage($bmp)
  try {
    $g.CopyFromScreen($r.Left,$r.Top,0,0,$bmp.Size)
    $colors=[Collections.Generic.HashSet[int]]::new()
    for($x=0;$x -lt $w;$x+=13){for($y=0;$y -lt $height;$y+=13){[void]$colors.Add($bmp.GetPixel($x,$y).ToArgb())}}
    if($colors.Count -lt 8){throw "Blank real UI capture: $name"}
    $bmp.Save((Join-Path $Evidence ($name+'.png')),[System.Drawing.Imaging.ImageFormat]::Png)
  } finally {$g.Dispose();$bmp.Dispose()}
}
function Launch($file,$prefix,$manual="") {
  $log=Join-Path $Evidence ($prefix+'.log')
  $p=Start-Process -FilePath $file -ArgumentList @('/NORESTART',('/LOG="'+$log+'"')) -PassThru
  $h=Wait-Wizard
  Capture $h ($prefix+'-welcome')
  [HnlWizardSmoke]::Click((Wait-Button $h 'Next'));Start-Sleep -Milliseconds 400
  [void](Wait-Button $h 'Next')
  Capture $h ($prefix+'-mode')
  if($manual){
    [HnlWizardSmoke]::ChooseManual($h)
    [HnlWizardSmoke]::Click((Wait-Button $h 'Next'))
    [void](Wait-Button $h 'Next')
    [void][HnlWizardSmoke]::SetForegroundWindow($h)
    Wait-ManualInput $h $manual
    Capture $h ($prefix+'-select')
  }
  [HnlWizardSmoke]::Click((Wait-Button $h 'Next'))
  $install=[IntPtr]::Zero
  for($i=0;$i -lt 80;$i++){
    $install=[HnlWizardSmoke]::AnyButton($h,'Install',$true)
    if($install -ne [IntPtr]::Zero){break}
    Start-Sleep -Milliseconds 150
  }
  if($install -eq [IntPtr]::Zero){throw 'No Ready page'}
  Capture $h ($prefix+'-ready')
  if($prefix -eq 'actual' -and [HnlWizardSmoke]::IsWindowEnabled($install)){throw 'CI has no eligible real AutoCAD: Install must be disabled'}
  if($prefix -ne 'actual' -and -not [HnlWizardSmoke]::IsWindowEnabled($install)){throw 'Valid dummy detection report should enable Install'}
  return [pscustomobject]@{Process=$p;Window=$h;Log=$log}
}
function Close-Wizard($run) {
  $h=$run.Window
  $cancel=[HnlWizardSmoke]::Button($h,'Cancel')
  if($cancel -ne [IntPtr]::Zero){[HnlWizardSmoke]::Click($cancel)} else {[HnlWizardSmoke]::Close($h)}
  Start-Sleep -Milliseconds 400
  # Standard Inno "Exit Setup?" confirmation, affirmative by keyboard.
  [System.Windows.Forms.SendKeys]::SendWait('%y')
  Start-Sleep -Milliseconds 500
  if([HnlWizardSmoke]::Wizard() -ne [IntPtr]::Zero){
    [System.Windows.Forms.SendKeys]::SendWait('{ENTER}')
    Start-Sleep -Milliseconds 500
  }
  if([HnlWizardSmoke]::Wizard() -ne [IntPtr]::Zero){throw 'Native wizard did not close after Cancel'}
  if(-not (Select-String -LiteralPath $run.Log -Pattern 'HNL helper SHA256 verified' -Quiet)){throw 'Exact wrapper did not extract and SHA-verify helper'}
}
# Actual distributable wrapper is exercised up to Ready only. Never click Install.
$run=Launch ((Resolve-Path $Setup).Path) 'actual'
[HnlWizardSmoke]::Click((Wait-Button $run.Window 'Back')); Start-Sleep -Milliseconds 300
[HnlWizardSmoke]::ChooseManual($run.Window)
[HnlWizardSmoke]::Click((Wait-Button $run.Window 'Next'))
[void](Wait-Button $run.Window 'Next')
Capture $run.Window 'actual-back-to-browse'
Close-Wizard $run
'Exact package: actual Inno welcome/AutoCAD Browse/Ready, no eligible CAD blocks Install; embedded helper SHA verified. No install.' | Set-Content (Join-Path $Evidence 'SMOKE.txt')
if($FixturePages){
  $root=Split-Path -Parent $PSScriptRoot
  $tmp=Join-Path ([IO.Path]::GetTempPath()) ('HNL-wizard-fixture-'+[Guid]::NewGuid())
  New-Item -ItemType Directory -Path $tmp|Out-Null
  try {
    Copy-Item (Join-Path $root 'installer\HNL.Layout.Universal.Setup.iss') $tmp
    Copy-Item (Join-Path $root 'installer\assets') (Join-Path $tmp 'assets') -Recurse
    & (Join-Path $PSScriptRoot 'Generate-SetupWizardBrand.ps1') -InstallerDir $tmp
    @'
package main
import("os";"time";"strings")
func main(){
args:=os.Args[1:];manual,report:="",""
if len(args)==1&&args[0]=="--uninstall"{return}
for i:=0;i+1<len(args);i+=2{switch args[i]{case "--acad":manual=args[i+1];case "--inspect-report":report=args[i+1]}}
if report!="" {
if manual==""{os.WriteFile(report,[]byte("FIXTURE automatic plan: AutoCAD 2023 and AutoCAD 2027\nAutoCAD 2023 (net48)\nAutoCAD 2027 (net10.0-windows)"),0600);return}
if !strings.HasSuffix(strings.ToLower(manual),"acad.exe"){os.WriteFile(report,[]byte("fixture did not receive manual path"),0600);os.Exit(2)}
os.WriteFile(report,[]byte("FIXTURE - no CAD writes\nAutoCAD 2023 (net48) - checked manual path:\n"+manual),0600);return
}
time.Sleep(5*time.Second);if os.Getenv("HNL_WIZARD_FIXTURE_RESULT")=="error"{os.Exit(1)}
}
'@ | Set-Content -Encoding ascii (Join-Path $tmp 'fixture.go')
    $dummy=Join-Path $tmp 'HNL-Layout-Helper.exe'
    & go build '-ldflags=-H=windowsgui' -o $dummy (Join-Path $tmp 'fixture.go')
    if($LASTEXITCODE){throw 'Fixture compile failed'}
    $sum=(Get-FileHash $dummy -Algorithm SHA256).Hash.ToLowerInvariant()
    $iscc=Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    $fixtureDest=Join-Path $tmp 'Fixture-Registered-App'
    $fixtureReg='HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{93F1D39B-594E-4A12-9B5A-9B2D973D4750}_is1'
    if(Test-Path -LiteralPath $fixtureReg){throw 'Fixture uninstall registration already exists'}
    & $iscc "/DHnlFixtureDir=$fixtureDest" '/DSetupOutput=HNL-Wizard-UI-Fixture'  '/DSetupTargets=FIXTURE - no AutoCAD writes' "/DHelperSha=$sum" (Join-Path $tmp 'HNL.Layout.Universal.Setup.iss')
    if($LASTEXITCODE){throw 'Fixture wizard compile failed'}
    $fixture=Join-Path $tmp 'wizard-output\HNL-Wizard-UI-Fixture.exe'
    $manual=Join-Path $tmp 'acad.exe'
    Set-Content -Path $manual -Value 'Fixture path only; not executable'
    $auto=Launch $fixture 'fixture-auto'
    [void](Wait-Button $auto.Window 'Install')
    if(-not [HnlWizardSmoke]::HasReadyText($auto.Window,'AutoCAD 2023') -or -not [HnlWizardSmoke]::HasReadyText($auto.Window,'AutoCAD 2027')){throw 'Automatic fixture Ready report did not show both detected versions'}
    Close-Wizard $auto
    'Default automatic plan went directly to Ready without file picker; fixture lists 2023 and 2027.'|Add-Content (Join-Path $Evidence 'SMOKE.txt')
    foreach($mode in @('success','error')){
      $env:HNL_WIZARD_FIXTURE_RESULT=$mode
      $f=Launch $fixture ("fixture-"+$mode) $manual
      [HnlWizardSmoke]::Click((Wait-Button $f.Window 'Install'));Start-Sleep -Milliseconds 1300
      Capture $f.Window ("fixture-"+$mode+'-progress')
      Start-Sleep -Milliseconds 5000
      Capture $f.Window ("fixture-"+$mode+'-result')
      if($mode -eq 'success'){
        [HnlWizardSmoke]::Click((Wait-Button $f.Window 'Finish'))
        Start-Sleep -Milliseconds 700
        if(-not (Test-Path -LiteralPath $fixtureReg)){throw 'Native Windows uninstall registration missing'}
        $reg=Get-ItemProperty -LiteralPath $fixtureReg
        if($reg.DisplayName -ne 'HNL Layout Manager Pro TEST'){throw 'Wrong native display name'}
        if(-not (Test-Path -LiteralPath (Join-Path $fixtureDest 'HNL-Layout-Helper.exe'))){throw 'Owned helper missing'}
        $uninstaller=Get-ChildItem -LiteralPath $fixtureDest -Filter 'unins*.exe' -File | Select-Object -First 1
        if(-not $uninstaller){throw 'Native uninstaller not installed'}
        $unlog=Join-Path $Evidence 'fixture-uninstall.log'
        $u=Start-Process -FilePath $uninstaller.FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+$unlog+'"')) -Wait -PassThru
        if($u.ExitCode -ne 0){throw "Fixture uninstall failed $($u.ExitCode)"}
        for($w=0;$w -lt 30 -and (Test-Path -LiteralPath $fixtureReg);$w++){Start-Sleep -Milliseconds 200}
        if(Test-Path -LiteralPath $fixtureReg){throw 'Native registration remained after uninstall'}
        if(Test-Path -LiteralPath (Join-Path $fixtureDest 'HNL-Layout-Helper.exe')){throw 'Fixture helper remained after uninstall'}
        'Native fixture install/uninstall registry and helper registration: PASS'|Add-Content (Join-Path $Evidence 'SMOKE.txt')
      } else { Close-Wizard $f }
      if([HnlWizardSmoke]::Wizard() -ne [IntPtr]::Zero){throw 'Fixture did not close'}
    }
    'Manual file input passed to harmless dummy read-only plan, then progress/success/error exercised. No AutoCAD/bundle writes.'|Add-Content (Join-Path $Evidence 'SMOKE.txt')
  }finally{
    Remove-Item Env:HNL_WIZARD_FIXTURE_RESULT -ErrorAction SilentlyContinue
    $left=[HnlWizardSmoke]::Wizard()
    if($left -ne [IntPtr]::Zero){
      [HnlWizardSmoke]::Close($left);Start-Sleep -Milliseconds 300
      [System.Windows.Forms.SendKeys]::SendWait('%y');Start-Sleep -Milliseconds 500
    }
    # Temp fixture only. Do not mask the original test exception if Windows still holds the EXE.
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
  }
}
