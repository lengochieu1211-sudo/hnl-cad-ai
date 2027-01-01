param([Parameter(Mandatory=$true)][string]$Root,[Parameter(Mandatory=$true)][string]$Exe)
$ErrorActionPreference='Stop'
$bundle=Join-Path $env:ProgramFiles 'Autodesk\ApplicationPlugins\HNL.DrawingDetailPro.bundle'
$log=Join-Path $Root 'artifacts\installer\INSTALL-SMOKE.txt'
if(Test-Path $bundle){throw "Refusing to touch existing HDP bundle in runner: $bundle"}
$cases=@(
  @{Name='8-8';Tasks='';Cad25='2025-net8';Cad26='2026-net8'},
  @{Name='10-8';Tasks='cad25net10';Cad25='2025-net10';Cad26='2026-net8'},
  @{Name='8-10';Tasks='cad26net10';Cad25='2025-net8';Cad26='2026-net10'},
  @{Name='10-10';Tasks='cad25net10,cad26net10';Cad25='2025-net10';Cad26='2026-net10'}
)
"Disposable Windows runner. Bundle $bundle" | Set-Content $log
$source=Join-Path $Root 'artifacts\bridges'
$all=@(Get-ChildItem $source -Recurse -Filter HNL.HDP.AutoCAD.dll)
if($all.Count -ne 11){throw "Expected 11 bridge DLLs"}
foreach($case in $cases){
  $setupArgs=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
  if($case.Tasks){$setupArgs+=('/TASKS='+$case.Tasks)}
  $proc=Start-Process -FilePath $Exe -ArgumentList $setupArgs -Wait -PassThru
  if($proc.ExitCode -ne 0){throw "Setup failed: $($case.Name), exit $($proc.ExitCode)"}
  $manifest=Join-Path $bundle 'PackageContents.xml'
  $reference=Join-Path $Root ('artifacts\manifests\PackageContents-'+$case.Name+'.xml')
  if(!(Test-Path $manifest) -or (Get-FileHash $manifest).Hash -ne (Get-FileHash $reference).Hash){throw "Wrong installed manifest: $($case.Name)"}
  [xml]$xml=Get-Content -Raw $manifest
  if($xml.ApplicationPackage.AppVersion -ne '0.1.5'){throw "Manifest version mismatch"}
  $entries=@($xml.SelectNodes('//ComponentEntry'))
  if($entries.Count -ne 9){throw "Expected 9 demand-load components"}
  $expected=@{'R19.0'='2013-2014';'R20.0'='2015-2016';'R21.0'='2017';'R22.0'='2018';'R23.0'='2019-2020';'R24.0'='2021-2024';'R25.0'=$case.Cad25;'R25.1'=$case.Cad26;'R26.0'='2027'}
  $max=@{'R19.0'='R19.1';'R20.0'='R20.1';'R21.0'='R21.0';'R22.0'='R22.0';'R23.0'='R23.1';'R24.0'='R24.3';'R25.0'='R25.0';'R25.1'='R25.1';'R26.0'='R26.0'}
  foreach($entry in $entries){
    $runtime=$entry.ParentNode.SelectSingleNode('RuntimeRequirements')
    $lo=$runtime.SeriesMin;$hi=$runtime.SeriesMax
    if(!$expected.ContainsKey($lo) -or $hi -ne $max[$lo] -or $runtime.OS -ne 'Win64'){throw "Bad runtime range $lo-$hi"}
    $want='./Contents/'+$expected[$lo]+'/HNL.HDP.AutoCAD.dll'
    if($entry.ModuleName -ne $want -or $entry.LoadOnCommandInvocation -ne 'True'){throw "Bad component module or demand-load $lo"}
    $cmds=@($entry.SelectNodes('Commands/Command'))
    if($cmds.Count -ne 1 -or $cmds[0].Global -ne 'HDP' -or $cmds[0].Local -ne 'HDP'){throw 'Command registration mismatch'}
    if(!(Test-Path (Join-Path $bundle $entry.ModuleName))){throw "Missing runtime DLL $lo"}
    $expected.Remove($lo)
  }
  if($expected.Count -ne 0){throw 'Missing runtime group'}
  $actual=@(Get-ChildItem (Join-Path $bundle 'Contents') -Filter '*.dll' -Recurse)
  if($actual.Count -ne 11){throw 'Incorrect DLL payload count'}
  foreach($dll in $all){
    $dest=Join-Path $bundle ('Contents\'+$dll.Directory.Name+'\'+$dll.Name)
    if(!(Test-Path $dest) -or (Get-FileHash $dest).Hash -ne (Get-FileHash $dll.FullName).Hash){throw "Installed DLL differs: $dest"}
  }
  if((Get-FileHash (Join-Path $bundle 'BUILD.txt')).Hash -ne (Get-FileHash (Join-Path $Root 'artifacts\BUILD.txt')).Hash){throw 'Installed build stamp differs'}
  if(!(Test-Path (Join-Path $bundle 'Assets\HNL-HDP.ico'))){throw 'Missing owned installer icon'}
  "PASS install $($case.Name): 9 exact demand-load groups, 11 verified DLLs, HDP, build stamp, icon" | Add-Content $log
  $un=@(Get-ChildItem $bundle -Filter 'unins*.exe' -File)
  if($un.Count -ne 1){throw 'Uninstaller missing or ambiguous'}
  $p=Start-Process -FilePath $un[0].FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -Wait -PassThru
  if($p.ExitCode -ne 0){throw "Uninstall failed $($p.ExitCode)"}
  Start-Sleep -Seconds 1
  foreach($relative in @('PackageContents.xml','Contents','Assets','BUILD.txt')){if(Test-Path (Join-Path $bundle $relative)){throw "Install residue $relative"}}
  if(Test-Path $bundle){throw "Bundle directory remained after uninstall; inspect runner"}
  "PASS cleanup $($case.Name): bundle removed" | Add-Content $log
}
'PASS 4/4 install-manifest-cleanup cases; AutoCAD host not installed.' | Add-Content $log
Get-Content $log