param([string]$Root,[string]$Exe,[string]$ActualSetup,[string]$FixtureSha,[switch]$NativeOnly)
$ErrorActionPreference='Stop'
$dest=Join-Path $env:ProgramFiles 'Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'
$log=Join-Path $Root 'artifacts\installer\INSTALL-SMOKE.txt'
if(Test-Path $dest){throw 'Refuse pre-existing bundle'}
if($NativeOnly){
 # Native command fallback is restricted to exact owned CAD aliases, never AutoLISP.
 $cadSource=Get-Content -Raw (Join-Path $Root 'src\HgpCad.cs')
 $coreSource=Get-Content -Raw (Join-Path $Root 'src\HgpCore.cs')
 if(!$cadSource.Contains('palette.Visible=true;RefreshPaletteTitle(doc,"Visible");paletteNamePending=true;') -or !$cadSource.Contains('RefreshPaletteTitle(doc,"Idle")') -or !$cadSource.Contains('[CommandMethod("HGP_DIAG"')){throw 'Palette identity refresh or diagnostic route missing'}
 $nativeSection=[regex]::Match($cadSource,'(?s)#if HGP_NATIVE_ONLY\s+// No unprefixed command registration.*?#endif').Value
 if(!$nativeSection -or ([regex]::Matches($nativeSection,'SendStringToExecute\(')).Count -ne 1 -or !$nativeSection.Contains('if(target!=null)doc.SendStringToExecute(target+" ",false,false,true);') -or !$nativeSection.Contains('string target=Choices.Fallback(name,revision==token&&ReferenceEquals(doc,CadApp.DocumentManager.MdiActiveDocument),IsIdle(),answer==System.Windows.MessageBoxResult.Yes);')){throw 'Native alias dispatch must use only confirmed allow-listed command'}
 if(!$coreSource.Contains('return active&&idle&&confirmed&&Enabled(name)?"HGP_"+NativeCommands.All.Single(x=>string.Equals(x,name,StringComparison.OrdinalIgnoreCase)):null;')){throw 'Native alias whitelist policy mismatch'}
 $allSource=@(Get-ChildItem (Join-Path $Root 'src') -Filter '*.cs' -File | ForEach-Object { Get-Content -Raw $_.FullName }) -join "`n"
 if(([regex]::Matches($allSource,'SendStringToExecute\(')).Count -ne 3 -or !$allSource.Contains('doc.SendStringToExecute("HGP ",false,false,true);') -or !$allSource.Contains('NativeRoutePolicy.Allowed(action,window.LegacyCommand)') -or !$allSource.Contains('if(!IdleCad())') -or !$allSource.Contains('NativeRoutePolicy.CanRun(action,route,ReferenceEquals(pendingDocument,doc)') -or !$allSource.Contains('TryDrawingFocus(doc)') -or !$allSource.Contains('PendingLifetime=TimeSpan.FromSeconds(10)')){throw 'Unexpected CAD command dispatch site or missing palette guards'}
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
$buildText=Get-Content -Raw (Join-Path $Root 'artifacts\BUILD.txt')
$stamp=[regex]::Match($buildText,'Build \(ICT\): ([0-9/ :]{16})').Groups[1].Value
if(!$stamp){throw 'Missing build stamp'}
foreach($dll in $source){
 $ascii=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($dll.FullName))
 $embedded=@([regex]::Matches($ascii,'HGP_BUILD:[0-9/ :]{16}')|ForEach-Object {$_.Value})
 if($embedded.Count -ne 1 -or $embedded[0] -ne ('HGP_BUILD:'+$stamp)){throw "Built bridge stamp mismatch $($dll.Directory.Name): $embedded expected $stamp"}
}
"PASS all 11 bridge assembly metadata HGP_BUILD: $stamp" | Add-Content $log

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
 if($xml.ApplicationPackage.AppVersion -ne '0.1.66' -or @($entries|Where-Object{$_.Version -ne '0.1.66' -or $_.AppDescription -notlike "*$stamp*"}).Count -gt 0){throw 'Manifest version or stamp mismatch'}
 foreach($entry in $entries){
  $commands=@($entry.SelectNodes('Commands/Command'))
  $originalNames=@('TKT','CFM','APFIELD','CFA','CFE','CFL','CFB','CFS','BAS','HNLATTSEL','HNLSEL','BASD','BASC','AF','AFM','LF','LFM','BF','OFT','FIELDOBJECTS')
  $expected=@('HGP','HGP_DIAG','HGP_NATIVE_CFE_PREVIEW','HGP_NATIVE_EXCEL')+@($originalNames | ForEach-Object { 'HGP_'+$_; 'HGP_NATIVE_'+$_ })
  if(@(Compare-Object ($expected|Sort-Object) (@($commands | ForEach-Object { $_.Global })|Sort-Object)).Count -ne 0 -or @($commands|Where-Object{$_.Local -ne $_.Global}).Count -ne 0){throw 'Manifest command identity mismatch'}
  if($commands.Count -ne 44 -or @($commands | Where-Object { $_.Global -ne 'HGP' -and $_.Global -notmatch '^HGP_(NATIVE_)?[A-Z_]+$' }).Count -gt 0){throw 'Command registrations incorrect or bare alias present'}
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
 "PASS $($case.Name) / 9 manifest groups / 43 original aliases + HGP_DIAG / 11 DLL hashes / $(if($NativeOnly){'zero LISP, no legacy route and allow-listed HGP-only dispatch'}else{'10 payload hashes'}) / uninstall" | Add-Content $log
}

if($NativeOnly){
 # Test the real installer and real registry API with synthetic PE version resources.
 # These executable names are never launched; they exist only inside RUNNER_TEMP.
 $fixtureRoot=Join-Path $env:RUNNER_TEMP 'hgp-cad-detect'
 $csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
 if(!(Test-Path $csc)){throw 'Fixture compiler missing'}
 New-Item -ItemType Directory -Force $fixtureRoot | Out-Null
 function Make-CadFixture([string]$label,[string]$version){
  $dir=Join-Path $fixtureRoot $label; New-Item -ItemType Directory -Force $dir | Out-Null
  $src=Join-Path $dir 'Fixture.cs'; $bin=Join-Path $dir 'acad.exe'
  "[assembly:System.Reflection.AssemblyFileVersion(""$version"")] public static class Synthetic { public static void Main() {} }" | Set-Content $src
  & $csc /nologo /target:exe "/out:$bin" $src
  if($LASTEXITCODE -ne 0 -or (Get-Item $bin).VersionInfo.FileVersion -ne $version){throw "Synthetic PE version mismatch: $version"}
  return $dir
 }
 $old25=Make-CadFixture 'old25' '25.0.188.0'
 $new25=Make-CadFixture 'new25' '25.0.189.0'
 $old26=Make-CadFixture 'old26' '25.1.178.0'
 $new26=Make-CadFixture 'new26' '25.1.179.0'
 $cad23=Make-CadFixture 'cad23' '24.2.51.0'
 $cad13=Make-CadFixture 'cad13' '19.0.55.0'
 $registrations=[Collections.Generic.List[object]]::new()
 function Add-CadFixture([string]$hive,[string]$view,[string]$release,[string]$id,[string]$location){
  $base=[Microsoft.Win32.RegistryKey]::OpenBaseKey([Microsoft.Win32.RegistryHive]([Enum]::Parse([Microsoft.Win32.RegistryHive],$hive)),[Microsoft.Win32.RegistryView]([Enum]::Parse([Microsoft.Win32.RegistryView],$view)))
  $path="SOFTWARE\Autodesk\AutoCAD\$release"
  $parent=$base.OpenSubKey($path,$true)
  $created=$null -eq $parent
  if($parent){$parent.Dispose()}
  $parent=$base.CreateSubKey($path)
  if($parent.OpenSubKey($id)){throw 'Refuse pre-existing fixture registry key'}
  $key=$parent.CreateSubKey($id);$key.SetValue('AcadLocation',$location);$key.Dispose();$parent.Dispose()
  $registrations.Add(@{Base=$base;Path=$path;Id=$id;Created=$created})
 }
 function Clear-CadFixtures {
  foreach($reg in @($registrations.ToArray())|Sort-Object -Property Created){
   $key=$reg.Base.OpenSubKey($reg.Path,$true)
   if($key){$key.DeleteSubKeyTree($reg.Id,$false);$empty=($key.SubKeyCount -eq 0 -and $key.ValueCount -eq 0);$key.Dispose();if($empty -and $reg.Created){$reg.Base.DeleteSubKey($reg.Path,$false)}}
   $reg.Base.Dispose()
  }
  $registrations.Clear()
 }
 function Auto-Install([string]$name,[string]$expected,[bool]$deny=$false,[string]$manual=''){
  $trace=Join-Path $fixtureRoot ($name+'.log')
  $args=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+$trace+'"'))
  if($manual){$args+=('/TASKS='+$manual)}
  $proc=Start-Process -FilePath $Exe -ArgumentList $args -PassThru -Wait
  if($deny){
   if($proc.ExitCode -eq 0 -or (Test-Path $dest)){throw "Ambiguous install should stop: $name"}
   "PASS CAD auto-detection refuses silent ambiguous runtime without explicit choice: $name" | Add-Content $log
   return
  }
  if($proc.ExitCode -ne 0){if(Test-Path $trace){Get-Content $trace | Write-Host};throw "Auto-detection fixture install failed: $name exit $($proc.ExitCode)"}
  $manifest=Join-Path $dest 'PackageContents.xml'
  $reference=Join-Path $Root ('artifacts\manifests\PackageContents-'+$expected+'.xml')
  if((Get-FileHash $manifest).Hash -ne (Get-FileHash $reference).Hash){throw "Auto-detected runtime wrong: $name"}
  $contents=Get-Content -Raw $trace
  if(([regex]::Matches($contents,'HGP verified installed SHA256:')).Count -ne 12){throw 'Installed manifest/DLL verification missing'}
  if($name -eq 'threshold-mixed'){
   if($contents -notmatch 'verified AutoCAD 2013' -or $contents -notmatch 'verified AutoCAD 2023'){throw 'Legacy installed release evidence missing'}
   if($contents -notmatch 'HGP verified owned manifest .*HGP-FIXTURE-OWNED.bundle' -or $contents -notmatch 'HGP demand-load candidate registry .*HGP-FIXTURE'){throw 'HGP duplicate scan evidence missing'}
   if($contents -match 'HGP verified owned manifest .*HGP-FIXTURE-UNRELATED.bundle'){throw 'Unrelated bundle falsely identified'}
   if(!(Test-Path $ownedDll) -or (Get-FileHash $ownedDll).Hash -ne $ownedHash -or !(Test-Path $unrelatedManifest)){throw 'Installer modified diagnostic fixture'}
   "PASS read-only duplicate + demand-load scan; unrelated bundle preserved" | Add-Content $log
  }
  $un=@(Get-ChildItem $dest -Filter 'unins*.exe' -File)
  $u=Start-Process -FilePath $un[0].FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART') -Wait -PassThru
  if($u.ExitCode -ne 0 -or (Test-Path $dest)){throw 'Fixture uninstall failed'}
  "PASS CAD auto-detection $name => $expected; manifest+11 DLL verified" | Add-Content $log
 }
 $owned=Join-Path $env:ProgramData 'Autodesk\ApplicationPlugins\HGP-FIXTURE-OWNED.bundle'
 $unrelated=Join-Path $env:ProgramData 'Autodesk\ApplicationPlugins\HGP-FIXTURE-UNRELATED.bundle'
 if((Test-Path $owned) -or (Test-Path $unrelated)){throw 'Refuse pre-existing duplicate-scan fixture'}
 try{
  New-Item -ItemType Directory -Force $owned,$unrelated | Out-Null
  $ownedDll=Join-Path $owned 'HNL.HGP.AutoCAD.dll'
  Copy-Item $source[0].FullName $ownedDll
  $ownedHash=(Get-FileHash $ownedDll).Hash
  Copy-Item (Join-Path $Root 'artifacts\manifests\PackageContents-8-8.xml') (Join-Path $owned 'PackageContents.xml')
  $unrelatedManifest=Join-Path $unrelated 'PackageContents.xml'
  '<ApplicationPackage ProductCode="{11111111-1111-1111-1111-111111111111}" AppVersion="9.9.9"><ComponentEntry ModuleName="HNL.HGP.AutoCAD.dll" /></ApplicationPackage>' | Set-Content $unrelatedManifest
  Add-CadFixture 'LocalMachine' 'Registry64' 'R25.0' 'ACAD-HGPFIXTURE:409' $new25
  $reg=$registrations[0];$key=$reg.Base.CreateSubKey($reg.Path+'\'+$reg.Id+'\Applications\HGP-FIXTURE')
  try{$key.SetValue('LOADER',$ownedDll)}finally{$key.Dispose()}
  Add-CadFixture 'CurrentUser' 'Registry32' 'R25.1' 'ACAD-HGPFIXTURE:409' $old26
  Add-CadFixture 'LocalMachine' 'Registry32' 'R24.2' 'ACAD-HGPFIXTURE:409' $cad23
  Add-CadFixture 'CurrentUser' 'Registry64' 'R19.0' 'ACAD-HGPFIXTURE:409' $cad13
  Auto-Install 'threshold-mixed' '10-8'
  Clear-CadFixtures
  Add-CadFixture 'CurrentUser' 'Registry64' 'R25.0' 'ACAD-HGPFIXTURE:409' $old25
  Add-CadFixture 'LocalMachine' 'Registry32' 'R25.1' 'ACAD-HGPFIXTURE:409' $new26
  Auto-Install 'threshold-inverse' '8-10'
  Add-CadFixture 'LocalMachine' 'Registry64' 'R25.0' 'ACAD-HGPFIXTURE2:409' $new25
  Auto-Install 'same-year-conflict' '' $true
  Auto-Install 'manual-conflict-override' '10-10' $false 'cad25net10,cad26net10'
  Clear-CadFixtures
  Add-CadFixture 'LocalMachine' 'Registry64' 'R25.0' 'ACAD-HGPFIXTURE:409' (Join-Path $fixtureRoot 'missing')
  Auto-Install 'stale-registry' '' $true
 }finally{Clear-CadFixtures; if(Test-Path $owned){Remove-Item -LiteralPath $owned -Recurse -Force};if(Test-Path $unrelated){Remove-Item -LiteralPath $unrelated -Recurse -Force}}
}

Get-Content $log
