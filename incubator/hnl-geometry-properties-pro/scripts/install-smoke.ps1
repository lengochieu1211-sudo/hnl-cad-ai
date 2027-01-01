param([string]$Root,[string]$Exe,[string]$ActualSetup,[string]$FixtureSha)
$ErrorActionPreference='Stop'
$dest=Join-Path ${env:CommonProgramFiles} '..\Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'
$dest=Join-Path $env:ProgramFiles 'Autodesk\ApplicationPlugins\HNL.GeometryPropertiesPro.bundle'
if(Test-Path $dest){throw 'Refuse pre-existing bundle'}
$fail=Start-Process $ActualSetup -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -PassThru -Wait
if($fail.ExitCode -eq 0 -or (Test-Path $dest)){throw 'Missing private payload must refuse install'}
foreach($a in @('8','10')){foreach($b in @('8','10')){
 $task=@();if($a -eq '10'){$task+='cad25net10'};if($b -eq '10'){$task+='cad26net10'}
 $args=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/TASKS='+($task -join ','))
 $e=Start-Process $Exe -ArgumentList $args -PassThru -Wait
 if($e.ExitCode -ne 0){throw "Fixture install failed $a $b $($e.ExitCode)"}
 [xml]$xml=Get-Content (Join-Path $dest 'PackageContents.xml')
 foreach($component in $xml.ApplicationPackage.Components){
  $entry=$component.ComponentEntry
  if(@($entry.Commands.Command).Count -ne 19){throw 'Command registrations incorrect'}
  $relative=$entry.ModuleName.Replace('./','')
  $actual=(Get-FileHash (Join-Path $dest $relative)).Hash
  $reference=(Get-FileHash (Join-Path $Root ('artifacts/bridges/'+$relative.Replace('Contents/','')))).Hash
  if($actual -ne $reference){throw 'Bridge hash mismatch'}
 }
 foreach($n in @('HGP_TKT_V101_ORIGINAL.lsp','HGP_TKT_V101_EXEC.lsp','HGP_FM_ORIGINAL.lsp','HGP_FM_EXEC.lsp','HGP_BAS_ORIGINAL.lsp','HGP_BAS_EXEC.lsp','HGP_LA_ORIGINAL.lsp','HGP_LA_EXEC.lsp','HGP_OFT_ORIGINAL.lsp','HGP_OFT_EXEC.lsp')){if((Get-FileHash (Join-Path $dest ('Resources/'+$n))).Hash -ne $FixtureSha){throw 'Fixture payload mismatch'}}
 $expected=Get-Content (Join-Path $Root "artifacts/manifests/PackageContents-$a-$b.xml") -Raw
 if((Get-Content (Join-Path $dest 'PackageContents.xml') -Raw) -ne $expected){throw 'Runtime selection manifest mismatch'}
 $un=Get-ChildItem $dest -Filter 'unins*.exe' | Select-Object -First 1
 $u=Start-Process $un.FullName -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -Wait -PassThru
 if($u.ExitCode -ne 0 -or (Test-Path (Join-Path $dest 'PackageContents.xml'))){throw 'Uninstall failed'}
 Write-Output "Fixture install / manifest / resource hashes / uninstall $a-$b PASS"
}}
