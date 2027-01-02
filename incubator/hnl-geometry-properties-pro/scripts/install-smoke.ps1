param([string]$Root,[string]$Exe,[string]$ActualSetup,[string]$FixtureSha,[switch]$NativeOnly)
$ErrorActionPreference='Stop'
$dest=Join-Path $env:ProgramFiles 'Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'
$log=Join-Path $Root 'artifacts\installer\INSTALL-SMOKE.txt'
if(Test-Path $dest){throw 'Refuse pre-existing bundle'}
if($NativeOnly){
 # Native command fallback is restricted to exact owned CAD aliases, never AutoLISP.
 $cadSource=Get-Content -Raw (Join-Path $Root 'src\HgpCad.cs')
 $coreSource=Get-Content -Raw (Join-Path $Root 'src\HgpCore.cs')
 $nativeSection=[regex]::Match($cadSource,'(?s)#if HGP_NATIVE_ONLY\s+// No unprefixed command registration.*?#endif').Value
 if(!$nativeSection -or ([regex]::Matches($nativeSection,'SendStringToExecute\(')).Count -ne 1 -or !$nativeSection.Contains('if(target!=null)doc.SendStringToExecute(target+" ",false,false,true);') -or !$nativeSection.Contains('string target=Choices.Fallback(name,revision==token&&ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument),IsIdle(),answer==System.Windows.MessageBoxResult.Yes);')){throw 'Native alias dispatch must use only confirmed allow-listed command'}
 if(!$coreSource.Contains('return active&&idle&&confirmed&&Enabled(name)?"HGP_"+NativeCommands.All.Single(x=>string.Equals(x,name,StringComparison.OrdinalIgnoreCase)):null;')){throw 'Native alias whitelist policy mismatch'}
 $allSource=@(Get-ChildItem (Join-Path $Root 'src') -Filter '*.cs' -File | ForEach-Object { Get-Content -Raw $_.FullName }) -join "`n"
 if(([regex]::Matches($allSource,'SendStringToExecute\(')).Count -ne 3 -or !$allSource.Contains('doc.SendStringToExecute("HGP ",false,false,true);') -or !$allSource.Contains('if(action==HgpAction.Native&&!NativeCommands.All.Contains(window.LegacyCommand))return;') -or !$allSource.Contains('if(!IdleCad())') -or !$allSource.Contains('ReferenceEquals(pendingDocument,doc)&&DateTime.UtcNow-pendingAt<=TimeSpan.FromSeconds(5)')){throw 'Unexpected CAD command dispatch site or missing palette guards'}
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
  $commands=@($entry.SelectNodes('Commands/Command'))
  $originalNames=@('TKT','CFM','APFIELD','CFA','CFE','CFL','CFB','CFS','BAS','HNLATTSEL','HNLSEL','BASD','BASC','AF','AFM','LF','LFM','BF','OFT','FIELDOBJECTS')
  $expected=@('HGP','HGP_NATIVE_CFE_PREVIEW','HGP_NATIVE_EXCEL')+@($originalNames | ForEach-Object { 'HGP_'+$_; 'HGP_NATIVE_'+$_ })
  if(@(Compare-Object ($expected|Sort-Object) (@($commands | ForEach-Object { $_.Global })|Sort-Object)).Count -ne 0 -or @($commands|Where-Object{$_.Local -ne $_.Global}).Count -ne 0){throw 'Manifest command identity mismatch'}
  if($commands.Count -ne 43 -or @($commands | Where-Object { $_.Global -ne 'HGP' -and $_.Global -notmatch '^HGP_(NATIVE_)?[A-Z_]+$' }).Count -gt 0){throw 'Command registrations incorrect or bare alias present'}
  if($NativeOnly -and $entry.LoadOnAutoCADStartup -ne 'True'){throw 'Native fallback startup is not registered'}
  if(!(Test-Path (Join-Path $dest $entry.ModuleName))){throw 'Missing selected runtime DLL'}
 }
 foreach($dll in $source){
  $target=Join-Path $dest ('Contents\'+$dll.Directory.Name+'\'+$dll.Name)
  if((Get-FileHash $target).Hash -ne (Get-FileHash $dll.FullName).Hash){throw 'Bridge hash mismatch'}
 }
 if($NativeOnly){
  if((Test-Path (Join-Path $dest 'Resources')) -or @(Get-ChildItem $dest -Recurse -File -Filter '*.lsp').Count -ne 0){throw 'Native package installed unexpected LISP resources'}
  foreach($dll in $source){$bytes=[IO.File]::ReadAllBytes($dll.FullName);$ascii=[Text.Encoding]::ASCII.GetString($bytes);$unicode=[Text.Encoding]::Unicode.GetString($bytes);foreach($forbidden in @('HGP_V101_RUN_3BFC0008','NativeTrial','_ORIGINAL.lsp','_EXEC.lsp','(progn (load','HGPFM:CMD_','HGPOFT:CMD_')){if($ascii.Contains($forbidden) -or $unicode.Contains($forbidden)){throw "Native DLL retained forbidden fallback $forbidden"}}}
 }else{
 foreach($n in @('HGP_TKT_V101_ORIGINAL.lsp','HGP_TKT_V101_EXEC.lsp','HGP_FM_ORIGINAL.lsp','HGP_FM_EXEC.lsp','HGP_BAS_ORIGINAL.lsp','HGP_BAS_EXEC.lsp','HGP_LA_ORIGINAL.lsp','HGP_LA_EXEC.lsp','HGP_OFT_ORIGINAL.lsp','HGP_OFT_EXEC.lsp')){if((Get-FileHash (Join-Path $dest ('Resources/'+$n))).Hash -ne $FixtureSha){throw 'Fixture payload mismatch'}}
 }
 $un=@(Get-ChildItem $dest -Filter 'unins*.exe' -File)
 if($un.Count -ne 1){throw 'Uninstaller missing or ambiguous'}
 $u=Start-Process -FilePath $un[0].FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -Wait -PassThru
 if($u.ExitCode -ne 0){throw 'Uninstall failed'}
 Start-Sleep -Seconds 1
 if(Test-Path $dest){throw 'Bundle remained after uninstall'}
 "PASS $($case.Name) / 9 manifest groups / 43 aliases / 11 DLL hashes / $(if($NativeOnly){'zero LISP, no legacy route and allow-listed HGP-only dispatch'}else{'10 payload hashes'}) / uninstall" | Add-Content $log
}
Get-Content $log
