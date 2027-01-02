# Read-only HGP diagnostic. Run in Windows PowerShell; no elevation required.
# The script never loads CAD DLLs, modifies registry, deletes, moves or installs files.
$roots=@("$env:ProgramFiles\Autodesk\ApplicationPlugins","$env:ProgramData\Autodesk\ApplicationPlugins","$env:APPDATA\Autodesk\ApplicationPlugins","$env:LOCALAPPDATA\Autodesk\ApplicationPlugins") | Select-Object -Unique
foreach($root in $roots){
 if(!(Test-Path -LiteralPath $root)){continue}
 Get-ChildItem -LiteralPath $root -Directory -Filter *.bundle -ErrorAction SilentlyContinue | ForEach-Object {
  if($_.Attributes -band [IO.FileAttributes]::ReparsePoint){return}
  $manifest=Join-Path $_.FullName 'PackageContents.xml'
  if(!(Test-Path -LiteralPath $manifest -PathType Leaf)){return}
  if((Get-Item -LiteralPath $manifest).Length -gt 1MB){return}
  $text=Get-Content -LiteralPath $manifest -Raw -ErrorAction SilentlyContinue
  if($text -notmatch 'ProductCode="\{F041FA9B-7C10-4B4C-B7E6-2579C37DD604\}"' -or $text -notmatch 'UpgradeCode="\{8821B0C1-379B-45CB-BAC4-A5B71E746E9E\}"' -or $text -notmatch 'HNL\.HGP\.AutoCAD\.dll'){return}
  $version=[regex]::Match($text,'AppVersion="([^"]+)"').Groups[1].Value
  [pscustomobject]@{Kind='HGP bundle';Version=$version;Path=$_.FullName}
  Get-ChildItem -LiteralPath $_.FullName -Recurse -File -Filter HNL.HGP.AutoCAD.dll -ErrorAction SilentlyContinue | ForEach-Object {
   $bytes=[IO.File]::ReadAllBytes($_.FullName)
   $stamp=([regex]::Match([Text.Encoding]::ASCII.GetString($bytes),'HGP_BUILD:([0-9/ :]{16})')).Groups[1].Value
   [pscustomobject]@{Kind='HGP DLL';Version=$_.VersionInfo.FileVersion;Build=$stamp;Path=$_.FullName;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
  }
 }
}
foreach($hive in @([Microsoft.Win32.RegistryHive]::LocalMachine,[Microsoft.Win32.RegistryHive]::CurrentUser)){
 foreach($view in @([Microsoft.Win32.RegistryView]::Registry64,[Microsoft.Win32.RegistryView]::Registry32)){
  try{$base=[Microsoft.Win32.RegistryKey]::OpenBaseKey($hive,$view);$cad=$base.OpenSubKey('SOFTWARE\Autodesk\AutoCAD');if(!$cad){continue}
   foreach($release in $cad.GetSubKeyNames()){if($release -notmatch '^R[0-9]+\.[0-9]+$'){continue};$rel=$cad.OpenSubKey($release);if(!$rel){continue}
    foreach($prod in $rel.GetSubKeyNames()){$apps=$rel.OpenSubKey("$prod\Applications");if(!$apps){continue}
     foreach($name in $apps.GetSubKeyNames()){$entry=$apps.OpenSubKey($name);if(!$entry){continue}
      $loader=[string]$entry.GetValue('LOADER','',[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames);$entry.Dispose()
      if([IO.Path]::GetFileName($loader.Trim('"')) -ieq 'HNL.HGP.AutoCAD.dll'){[pscustomobject]@{Kind='HGP demand-load';Registry="$hive/$view/$release/$prod/Applications/$name";Path=$loader}}
     };$apps.Dispose()
    };$rel.Dispose()
   };$cad.Dispose()
  }catch{Write-Warning "Could not inspect $hive/$($view): $_"}
  finally{if($base){$base.Dispose();$base=$null}}
 }
}
# Actual loaded assembly must be confirmed inside AutoCAD with HGP_DIAG.
