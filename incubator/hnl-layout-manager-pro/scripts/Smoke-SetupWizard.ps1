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
 [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h,out RECT r);
 [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,uint m,IntPtr w,IntPtr l);
 public struct RECT {public int Left,Top,Right,Bottom;}
 public static string Text(IntPtr h) { var b=new StringBuilder(1024); GetWindowText(h,b,b.Capacity); return b.ToString(); }
 public static string Class(IntPtr h) { var b=new StringBuilder(256); GetClassName(h,b,b.Capacity); return b.ToString(); }
 public static IntPtr Wizard() { IntPtr result=IntPtr.Zero; EnumWindows((h,l)=>{if(IsWindowVisible(h)&&Class(h)=="TWizardForm" && Text(h).Contains("HNL Layout Manager Pro")){result=h;return false;}return true;},IntPtr.Zero);return result;}
 public static IntPtr Button(IntPtr parent,string label) { IntPtr result=IntPtr.Zero;EnumChildWindows(parent,(h,l)=>{if(IsWindowVisible(h)&&IsWindowEnabled(h)&&Text(h).Replace("&","").Trim().TrimEnd('>').Trim().Equals(label,StringComparison.OrdinalIgnoreCase)&&Class(h).Contains("Button")){result=h;return false;}return true;},IntPtr.Zero);return result; }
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
function Launch($file,$prefix) {
  $log=Join-Path $Evidence ($prefix+'.log')
  $p=Start-Process -FilePath $file -ArgumentList @('/NORESTART',('/LOG="'+$log+'"')) -PassThru
  $h=Wait-Wizard
  Capture $h ($prefix+'-welcome')
  [HnlWizardSmoke]::Click((Wait-Button $h 'Next'));Start-Sleep -Milliseconds 400
  [void](Wait-Button $h 'Install')
  Capture $h ($prefix+'-ready')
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
Close-Wizard $run
'Exact package: real Inno wizard welcome/ready + extracted helper SHA256 confirmed. No install.' | Set-Content (Join-Path $Evidence 'SMOKE.txt')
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
import("os";"time")
func main(){time.Sleep(5*time.Second);if os.Getenv("HNL_WIZARD_FIXTURE_RESULT")=="error"{os.Exit(1)}}
'@ | Set-Content -Encoding ascii (Join-Path $tmp 'fixture.go')
    $dummy=Join-Path $tmp 'HNL-Layout-Helper.exe'
    & go build '-ldflags=-H=windowsgui' -o $dummy (Join-Path $tmp 'fixture.go')
    if($LASTEXITCODE){throw 'Fixture compile failed'}
    $sum=(Get-FileHash $dummy -Algorithm SHA256).Hash.ToLowerInvariant()
    $iscc=Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    & $iscc '/DSetupOutput=HNL-Wizard-UI-Fixture' '/DSetupTargets=FIXTURE - no AutoCAD writes' "/DHelperSha=$sum" (Join-Path $tmp 'HNL.Layout.Universal.Setup.iss')
    if($LASTEXITCODE){throw 'Fixture wizard compile failed'}
    $fixture=Join-Path $tmp 'wizard-output\HNL-Wizard-UI-Fixture.exe'
    foreach($mode in @('success','error')){
      $env:HNL_WIZARD_FIXTURE_RESULT=$mode
      $f=Launch $fixture ("fixture-"+$mode)
      [HnlWizardSmoke]::Click((Wait-Button $f.Window 'Install'));Start-Sleep -Milliseconds 1300
      Capture $f.Window ("fixture-"+$mode+'-progress')
      Start-Sleep -Milliseconds 5000
      Capture $f.Window ("fixture-"+$mode+'-result')
      if($mode -eq 'success'){
        [HnlWizardSmoke]::Click((Wait-Button $f.Window 'Finish'))
        Start-Sleep -Milliseconds 700
      } else { Close-Wizard $f }
      if([HnlWizardSmoke]::Wizard() -ne [IntPtr]::Zero){throw 'Fixture did not close'}
    }
    'Progress/success/error exercised in same wizard with harmless dummy helper. No AutoCAD/bundle writes.'|Add-Content (Join-Path $Evidence 'SMOKE.txt')
  }finally{
    Remove-Item Env:HNL_WIZARD_FIXTURE_RESULT -ErrorAction SilentlyContinue
    Remove-Item $tmp -Recurse -Force
  }
}
