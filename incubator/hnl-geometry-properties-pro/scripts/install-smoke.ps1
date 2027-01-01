param([string]$Root,[string]$Exe,[string]$ActualSetup,[string]$FixtureSha,[switch]$NativeOnly)
$ErrorActionPreference='Stop'
$dest=Join-Path $env:ProgramFiles 'Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'
$log=Join-Path $Root 'artifacts\installer\INSTALL-SMOKE.txt'
if(Test-Path $dest){throw 'Refuse pre-existing bundle'}
if($NativeOnly){
 New-Item -ItemType Directory -Force (Join-Path $dest 'Resources') | Out-Null
 $sentinel=Join-Path $dest 'Resources\preserve.txt'
 'keep' | Set-Content $sentinel
 $fail=Start-Process -FilePath $Exe -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -PassThru -Wait
 if($fail.ExitCode -eq 0 -or (Get-Content $sentinel) -ne 'keep'){throw 'Native installer must refuse transitional resources without deleting them'}
 Remove-Item $dest -Recurse -Force
 'PASS native setup refuses transitional resource directory without deleting data' | Set-Content $log
}else{
$fail=Start-Process -FilePath $ActualSetup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -PassThru -Wait
if($fail.ExitCode -eq 0 -or (Test-Path $dest)){throw 'Missing private payload must refuse install'}
'PASS actual setup refuses absent private payload' | Set-Content $log
}
$cases=@(
 @{Name='8-8';Tasks=''},
 @{Name='10-8';Tasks='cad25net10'},
 @{Name='8-10';Tasks='cad26net10'},
 @{Name='10-10';Tasks='cad25net10,cad26net10'}
)
$source=@(Get-ChildItem (Join-Path $Root 'artifacts\bridges') -Recurse -Filter HNL.HGP.AutoCAD.dll)
if($source.Count -ne 11){throw 'Expected 11 bridge DLLs'}
foreach($case in $cases){
 $setupArgs=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
 if($case.Tasks){$setupArgs+=('/TASKS='+$case.Tasks)}
 $e=Start-Process -FilePath $Exe -ArgumentList $setupArgs -PassThru -Wait
 if($e.ExitCode -ne 0){throw "Fixture install failed $($case.Name) $($e.ExitCode)"}
 $manifest=Join-Path $dest 'PackageContents.xml'
 $reference=Join-Path $Root ('artifacts\manifests\PackageContents-'+$case.Name+'.xml')
 if((Get-FileHash $manifest).Hash -ne (Get-FileHash $reference).Hash){throw "Runtime selection manifest mismatch $($case.Name)"}
 [xml]$xml=Get-Content -Raw $manifest
 $entries=@($xml.SelectNodes('//ComponentEntry'))
 if($entries.Count -ne 9){throw 'Runtime groups incorrect'}
 foreach($entry in $entries){
  if(@($entry.SelectNodes('Commands/Command')).Count -ne 39){throw 'Command registrations incorrect'}
  if(!(Test-Path (Join-Path $dest $entry.ModuleName))){throw 'Missing selected runtime DLL'}
 }
 foreach($dll in $source){
  $target=Join-Path $dest ('Contents\'+$dll.Directory.Name+'\'+$dll.Name)
  if((Get-FileHash $target).Hash -ne (Get-FileHash $dll.FullName).Hash){throw 'Bridge hash mismatch'}
 }
 if($NativeOnly){
  if((Test-Path (Join-Path $dest 'Resources')) -or @(Get-ChildItem $dest -Recurse -File -Filter '*.lsp').Count -ne 0){throw 'Native package installed unexpected LISP resources'}
  foreach($dll in $source){$bytes=[IO.File]::ReadAllBytes($dll.FullName);$ascii=[Text.Encoding]::ASCII.GetString($bytes);$unicode=[Text.Encoding]::Unicode.GetString($bytes);foreach($forbidden in @('SendStringToExecute','HGP_V101_RUN_3BFC0008','NativeTrial','_ORIGINAL.lsp','_EXEC.lsp')){if($ascii.Contains($forbidden) -or $unicode.Contains($forbidden)){throw "Native DLL retained forbidden fallback $forbidden"}}}
 }else{
 foreach($n in @('HGP_TKT_V101_ORIGINAL.lsp','HGP_TKT_V101_EXEC.lsp','HGP_FM_ORIGINAL.lsp','HGP_FM_EXEC.lsp','HGP_BAS_ORIGINAL.lsp','HGP_BAS_EXEC.lsp','HGP_LA_ORIGINAL.lsp','HGP_LA_EXEC.lsp','HGP_OFT_ORIGINAL.lsp','HGP_OFT_EXEC.lsp')){if((Get-FileHash (Join-Path $dest ('Resources/'+$n))).Hash -ne $FixtureSha){throw 'Fixture payload mismatch'}}
 }
 $un=@(Get-ChildItem $dest -Filter 'unins*.exe' -File)
 if($un.Count -ne 1){throw 'Uninstaller missing or ambiguous'}
 $u=Start-Process -FilePath $un[0].FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -Wait -PassThru
 if($u.ExitCode -ne 0){throw 'Uninstall failed'}
 Start-Sleep -Seconds 1
 if(Test-Path $dest){throw 'Bundle remained after uninstall'}
 "PASS $($case.Name) / 9 manifest groups / 39 aliases / 11 DLL hashes / $(if($NativeOnly){'zero LISP and no fallback symbol'}else{'10 payload hashes'}) / uninstall" | Add-Content $log
}
Get-Content $log
