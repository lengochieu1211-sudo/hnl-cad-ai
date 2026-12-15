# Windows file-install smoke test only. Do not run on a user's configured machine.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true') { throw 'Use only on clean GitHub Actions Windows runners' }
Set-Location (Split-Path $PSScriptRoot -Parent)
$root=Join-Path $env:LOCALAPPDATA 'HNL\CAD MCP Pro'
$bundle=Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\HNL.CadMcp.bundle'
if ((Test-Path $root) -or (Test-Path $bundle)) { throw 'Not a clean runner; abort' }
# Exercise the actual aggregation function with synthetic entities, no COM host.
$bridgeSource=[IO.File]::ReadAllText((Join-Path $PWD 'bridge.ps1'),[Text.Encoding]::UTF8)
$tok=$null;$errs=$null
$ast=[System.Management.Automation.Language.Parser]::ParseInput($bridgeSource,[ref]$tok,[ref]$errs)
if($errs.Count){throw 'Bridge syntax invalid'}
foreach($helper in @('ReadMeasureValue','MetricLengthScale')){
 $helperAst=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $helper},$true)
 if($null -eq $helperAst){throw "Missing helper $helper"}
 . ([scriptblock]::Create($helperAst.Extent.Text))
}
$fn=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'MeasureLayer'},$true)
if($null -eq $fn){throw 'Measurement function missing'}
. ([scriptblock]::Create($fn.Extent.Text))
$mock=[pscustomobject]@{Count=5;Entities=@(
  [pscustomobject]@{Layer='TRAN';ObjectName='AcDbHatch';Area=6000000},
  [pscustomobject]@{Layer='tran';ObjectName='AcDbHatch';Area=4000000},
  [pscustomobject]@{Layer='TRAN';ObjectName='AcDbPolyline';Closed=$true;Area=6000000;Length=10000},
  [pscustomobject]@{Layer='TRAN';ObjectName='AcDbLine';Length=2000},
  [pscustomobject]@{Layer='TRAN2';ObjectName='AcDbHatch';Area=99000000}
)}
$mock|Add-Member ScriptMethod Item {param($i) $this.Entities[$i]}
$area=MeasureLayer $mock 'TRAN' 'area' $true 4
if($area.total -ne 10000000 -or $area.metric_total -ne 10 -or $area.measured -ne 2 -or $area.filtered -ne 2 -or !$area.complete){throw 'Hatch measure synthetic mismatch'}
$all=MeasureLayer $mock 'TRAN' 'area' $false 4
if($all.total -ne 16000000 -or $all.unsupported -ne 1 -or $all.complete){throw 'All area synthetic mismatch'}
$length=MeasureLayer $mock 'TRAN' 'length' $false 4
if($length.metric_total -ne 12 -or $length.unsupported -ne 2 -or $length.complete){throw 'Length synthetic mismatch'}
$count=MeasureLayer $mock 'TRAN' 'count' $false 4
if($count.total -ne 4 -or $count.metric_total -ne $null -or !$count.complete){throw 'Count synthetic mismatch'}
$cm=MeasureLayer $mock 'TRAN' 'area' $true 5
if([Math]::Abs($cm.metric_total-1000) -gt 0.00001){throw 'R56 cm area conversion'}
$unknown=MeasureLayer $mock 'TRAN' 'length' $false 0
if($null -ne $unknown.metric_total){throw 'R56 unitless conversion'}
$mock.Count=25001
$rejected=$false;try{MeasureLayer $mock 'TRAN' 'area' $true 4|Out-Null}catch{$rejected=$true}
if(!$rejected){throw 'Oversize measurement accepted'}
Write-Host 'R49 MCP layer aggregation synthetic PASS (no COM runtime)'
$fn=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'QueryEntities'},$true)
if($null -eq $fn){throw 'Query function missing'}
. ([scriptblock]::Create($fn.Extent.Text))
$mock.Count=4
$mock.Entities=@(
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbText';Handle='A1';TextString='TC01 SECRET_FIXTURE'},
 [pscustomobject]@{Layer='tran';ObjectName='AcDbMText';Handle='A2';TextString='tc01'},
 [pscustomobject]@{Layer='TRAN2';ObjectName='AcDbText';Handle='A3';TextString='TC01'},
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbBlockReference';Handle='A4';EffectiveName='CUA'}
)
$q=QueryEntities $mock ([pscustomobject]@{layer='TRAN';text_contains='tc01';limit=1})
if($q.matched -ne 2 -or $q.rows.Count -ne 1 -or $q.rows[0].handle -ne 'A1' -or $q.next_offset -ne 1 -or !$q.complete -or ($q|ConvertTo-Json -Depth 8) -match 'SECRET_FIXTURE'){throw 'Query filter/pagination/privacy failed'}
$q=QueryEntities $mock ([pscustomobject]@{layer='TRAN';text_contains='tc01';limit=1;offset=1})
if($q.rows[0].handle -ne 'A2' -or $null -ne $q.next_offset){throw 'Query second page failed'}
$q=QueryEntities $mock ([pscustomobject]@{block_name='cua';handle='a4'})
if($q.matched -ne 1 -or $q.rows[0].effective_name -ne 'CUA'){throw 'Block/handle filter failed'}
$mock.Count=5
$mock.Entities=@(
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbHatch';Handle='B1';Area=6000000;Color=3;Visible=$true},
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbHatch';Handle='B2';Area=1000000;Color=1;Visible=$true},
 [pscustomobject]@{Layer='TRAN2';ObjectName='AcDbHatch';Handle='B3';Area=4000000;Color=3;Visible=$false},
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbLine';Handle='B4';Length=2000;Color=3;Visible=$true},
 [pscustomobject]@{Layer='TRAN';ObjectName='AcDbPolyline';Handle='B5';Area=8000000;Closed=$false;Color=3;Visible=$true}
)
$q=QueryEntities $mock ([pscustomobject]@{layer='TRAN';kind='AcDbHatch';where=@(@{field='area';op='between';value=2000000;upper=8000000},@{field='color';op='eq';value=3})})
if($q.matched -ne 1 -or $q.rows[0].handle -ne 'B1' -or !$q.complete){throw 'R55 typed area and color AND failed'}
$q=QueryEntities $mock ([pscustomobject]@{where=@(@{field='area';op='gt';value=2000000},@{field='length';op='gte';value=2000});match='any'})
if($q.matched -ne 3 -or $q.unavailable -ne 2 -or $q.complete){throw 'R55 OR/unknown failed'}
$q=QueryEntities $mock ([pscustomobject]@{where=@(@{field='closed';op='ne';value=$true})})
if($q.matched -ne 1 -or $q.rows[0].handle -ne 'B5' -or $q.unavailable -ne 4 -or $q.complete){throw 'R55 false vs unsupported failed'}
$q=QueryEntities $mock ([pscustomobject]@{where=@(@{field='layer';op='starts_with';value='tran'},@{field='visible';op='eq';value=$false})})
if($q.matched -ne 1 -or $q.rows[0].handle -ne 'B3' -or !$q.complete){throw 'R55 string/boolean query failed'}
Write-Host 'R55 typed predicates AND/OR, area, color, unknown and raw units synthetic PASS (not COM runtime)'
$q=QueryEntities $mock ([pscustomobject]@{handles=@('b1','B3');kind='AcDbHatch';aggregate='area';limit=1}) 4
if($q.matched -ne 2 -or $q.rows.Count -ne 1 -or $q.aggregate.measured -ne 2 -or $q.aggregate.total -ne 10000000 -or [Math]::Abs($q.aggregate.metric_total-10) -gt 0.00001 -or $q.aggregate.min -ne 4000000 -or $q.aggregate.max -ne 6000000 -or $q.aggregate.average -ne 5000000 -or !$q.aggregate.complete){throw 'R56 aggregate across pages or handle intersection failed'}
$q=QueryEntities $mock ([pscustomobject]@{handles=@('B1','B4');aggregate='area'}) 4
if($q.aggregate.measured -ne 1 -or $q.aggregate.unsupported -ne 1 -or $q.aggregate.complete){throw 'R56 incomplete aggregate'}
$q=QueryEntities $mock ([pscustomobject]@{handles=@('FFFF');aggregate='count'})
if($q.matched -ne 0 -or $q.aggregate.total -ne 0 -or $null -ne $q.aggregate.average -or $q.complete -or $q.aggregate.complete -or $q.unobserved_handles.Count -ne 1 -or $q.unobserved_handles[0] -ne 'FFFF'){throw 'R57 unobserved handle coverage'}
$q=QueryEntities $mock ([pscustomobject]@{handles=@('B1','B4');kind='AcDbHatch';aggregate='count'})
if($q.requested_handles -ne 2 -or $q.observed_handles -ne 2 -or $q.unobserved_handles.Count -ne 0 -or $q.matched -ne 1 -or !$q.complete -or !$q.aggregate.complete){throw 'R57 observed handles excluded by filters must not be missing'}
$q=QueryEntities $mock ([pscustomobject]@{handles=@('B1','FFFF');aggregate='area'}) 4
if($q.matched -ne 1 -or $q.aggregate.total -ne 6000000 -or $q.complete -or $q.aggregate.complete -or $q.observed_handles -ne 1){throw 'R57 partial handle coverage'}
$mock.Entities[0].Area=$null
$q=QueryEntities $mock ([pscustomobject]@{handles=@('B1');aggregate='area'}) 4
if($q.aggregate.failed -ne 1 -or $q.aggregate.measured -ne 0 -or $q.aggregate.complete){throw 'R56 null property treated as zero'}
Write-Host 'R56 handle filters, aggregation over all matches, metric and null handling synthetic PASS (not COM runtime)'
$mock.Count=25001
$rejected=$false;try{QueryEntities $mock ([pscustomobject]@{})|Out-Null}catch{$rejected=$true}
if(!$rejected){throw 'Oversize query accepted'}
Write-Host 'R51 query AND filters, pagination, identity and text privacy synthetic PASS (not COM runtime)'
$setup=(Resolve-Path 'dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R57_TEST.exe').Path
$log=Join-Path $PWD 'dist/install-smoke.log'
# Simulate an older install that did not install any optional task (R52 state).
$optOutLog=Join-Path $PWD 'dist/voice-optout-fixture.log'
$p=Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/TASKS=""',('/LOG="'+$optOutLog+'"')) -Wait -PassThru
if($p.ExitCode -ne 0 -or (Test-Path (Join-Path $root 'Voice-R52/manifest.sha256'))){throw 'No-voice upgrade fixture failed'}
# No /TASKS override: test actual default when upgrading an existing installation.
$p=Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+$log+'"')) -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Install exit $($p.ExitCode)" }
$engine=Join-Path $root 'HNL-CAD-MCP.exe'
$voiceManifest=Join-Path $root 'Voice-R52/manifest.sha256'
if(!(Test-Path $voiceManifest)){
  # Emit limited diagnostics without signed download URLs or full install logs.
  if(Test-Path -LiteralPath $log){Get-Content -LiteralPath $log | Where-Object {$_ -match 'HNL Voice task selected:|HNL Voice setup exit code:|HNL Voice not ready'} | Select-Object -Last 10 | Write-Host}
  $voiceLog=Join-Path $root 'voice-setup.log'
  if(Test-Path -LiteralPath $voiceLog){Get-Content -LiteralPath $voiceLog -Encoding UTF8 | Select-Object -Last 16 | ForEach-Object {($_ -replace 'https?://\S+','[URL REDACTED]') | Write-Host}}
  else{Write-Host 'Voice diagnostic log missing'}
  throw 'Automatic Voice installation missing'
}
if((Get-Content $log -Raw) -notmatch 'HNL Voice setup exit code: 0'){throw 'Voice installer did not report success'}
$voiceHash=(Get-FileHash $voiceManifest).Hash
& $engine --setup-voice
if($LASTEXITCODE -ne 0 -or (Get-FileHash $voiceManifest).Hash -ne $voiceHash){throw 'Voice reuse failed'}
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test-local-voice-windows.ps1 -ActualInference
if($LASTEXITCODE -ne 0){throw 'Installed Voice inference failed'}
Write-Host 'R54 default upgrade from no-voice installation + native setup/reuse/inference PASS (no mic/loa)'
if ((& $engine --version) -ne '0.4.6-test') { throw 'Engine version mismatch' }
# Exercise installed executable's stdin/stdout contract without an API key or CAD.
$demo = '{"Action":"plan","Provider":"Demo","Model":"offline-test","Units":4}' | & $engine --palette | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $demo.ok -or $demo.version -ne '0.4.6-test' -or $demo.result.shapes.Count -ne 2 -or $demo.result.shapes[0].kind -ne 'rectangle' -or $demo.result.shapes[1].kind -ne 'circle') { throw 'Installed engine Demo protocol failed' }
# No-key catalog must work on a clean runner without any network request.
Remove-Item Env:GEMINI_API_KEY -ErrorAction SilentlyContinue
Remove-Item Env:GOOGLE_API_KEY -ErrorAction SilentlyContinue
$catalog='{"Action":"models","Provider":"Gemini"}' | & $engine --palette | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $catalog.ok -or $catalog.model_source -ne 'reference' -or $catalog.result.Count -lt 1) {throw 'Offline model catalog failed'}
Write-Host 'Installed offline model catalog PASS'
$local='{"Action":"plan","Provider":"HNL Offline","Units":4,"Prompt":"vẽ đường tròn tâm (0,0) bán kính 123"}' | & $engine --palette | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not $local.ok -or $local.result.shapes.Count -ne 1 -or $local.result.shapes[0].radius -ne 123) {throw 'Offline geometry planner failed'}
Write-Host 'Installed offline geometry planner PASS (no AutoCAD runtime)' 
# Exercise the same redirected UTF-8 process pipe used by the .NET Palette.
$psi=[System.Diagnostics.ProcessStartInfo]::new($engine,'--palette')
$psi.UseShellExecute=$false; $psi.CreateNoWindow=$true; $psi.RedirectStandardInput=$true; $psi.RedirectStandardOutput=$true
$psi.StandardOutputEncoding=[Text.Encoding]::UTF8
$proc=[Diagnostics.Process]::Start($psi)
$raw=[Text.Encoding]::UTF8.GetBytes('{"Action":"plan","Provider":"Demo","Units":4,"Prompt":"Vẽ hình chữ nhật"}')
$proc.StandardInput.BaseStream.Write($raw,0,$raw.Length); $proc.StandardInput.Close()
$read=$proc.StandardOutput.ReadToEndAsync()
if (-not $proc.WaitForExit(30000)) { $proc.Kill(); throw 'Palette pipe timed out' }
$pipe=$read.GetAwaiter().GetResult() | ConvertFrom-Json
if ($proc.ExitCode -ne 0 -or -not $pipe.ok -or $pipe.result.shapes.Count -ne 2) {throw 'Palette UTF-8 process pipe failed'}
$proc.Dispose()
Write-Host 'Palette redirected UTF-8 process pipe PASS (no AutoCAD runtime)'
$mcp = '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | & $engine --mcp | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or -not ($mcp.result.tools.name -contains 'cad_draw') -or -not ($mcp.result.tools.name -contains 'cad_measure_layer') -or -not ($mcp.result.tools.name -contains 'cad_query_entities')) { throw 'Installed engine MCP protocol failed' }
if ((Get-FileHash $engine).Hash -ne (Get-FileHash 'stage/HNL-CAD-MCP.exe').Hash) {throw 'Engine mismatch'}
$desktop=Join-Path $root 'Desktop'
foreach($f in Get-ChildItem 'stage/Desktop' -File -Recurse){
 $relative=$f.FullName.Substring((Resolve-Path 'stage/Desktop').Path.Length+1)
 $dest=Join-Path $desktop $relative
 if (-not (Test-Path $dest) -or (Get-FileHash $dest).Hash -ne (Get-FileHash $f.FullName).Hash){throw "Desktop resource mismatch: $relative"}
}
$market=Get-Content -LiteralPath (Join-Path $desktop 'marketplace/.agents/plugins/marketplace.json') -Raw | ConvertFrom-Json
$entry=$market.plugins[0]
if ($entry.policy.installation -ne 'AVAILABLE' -or $entry.policy.authentication -ne 'ON_INSTALL' -or $entry.category -ne 'Productivity'){throw 'Desktop marketplace metadata incomplete'}
$register=Get-Content -LiteralPath (Join-Path $desktop 'Configure-ChatGPT.cmd') -Raw
if ($register -notmatch 'codex plugin marketplace add' -or $register -notmatch 'choice /C YN'){throw 'Missing opt-in registration helper'}
$launch=Join-Path $desktop 'marketplace/plugins/hnl-cad/server/HNL-CAD-MCP.exe'
$local='{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25"}}','{"jsonrpc":"2.0","id":2,"method":"tools/list"}' | & $launch --desktop-mcp
if ($LASTEXITCODE -ne 0 -or $local.Count -ne 2){throw 'Desktop stdio forward failed'}
$list=$local[1] | ConvertFrom-Json
if (-not ($list.result.tools.name -contains 'cad_draw') -or -not ($list.result.tools.name -contains 'cad_measure_layer') -or -not ($list.result.tools.name -contains 'cad_query_entities')){throw 'Desktop tools missing'}
# Execute the shipped diagnostic itself, not just the underlying launcher.
foreach($voiceFile in @('Setup-Voice.cmd','Setup-Voice.ps1','VOICE_PACK.md')){if(!(Test-Path -LiteralPath (Join-Path $desktop $voiceFile))){throw 'Missing optional voice provisioning kit'}}
$probe=Join-Path $desktop 'Probe-Desktop.ps1'
$tokens=$null; $errors=$null
[void][System.Management.Automation.Language.Parser]::ParseFile($probe,[ref]$tokens,[ref]$errors)
if ($errors.Count) {throw 'Desktop probe syntax invalid'}
foreach ($mode in @('engine','launcher')) {
  $probeArgs=@('-NoProfile','-ExecutionPolicy','Bypass','-File',$probe)
  if ($mode -eq 'launcher') { $probeArgs += '-DesktopLauncher' }
  $probeOutput = & powershell.exe @probeArgs | Out-String
  $probeExit = $LASTEXITCODE
  Write-Host ('R44 probe {0}: exit {1}' -f $mode,$probeExit)
  Write-Host $probeOutput
  if ($probeExit -ne 0 -or $probeOutput -notmatch 'MCP STDIO: PASS' -or $probeOutput -notmatch 'CAD HOST: NOT TESTED' -or $probeOutput -notmatch 'AI CLIENT / ACCOUNT / WRITE / UNDO / GOLDEN: NOT TESTED') {throw "Desktop probe failed: $mode"}
}
# Clean runner has no AutoCAD. The host test must fail closed.
$negative = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $probe -DesktopLauncher -HostRead | Out-String
$negativeExit = $LASTEXITCODE
Write-Host ('R44 missing-host probe: exit {0}' -f $negativeExit)
Write-Host $negative
if ($negativeExit -eq 0 -or $negative -match 'CAD HOST READ: PASS') {throw 'Desktop host probe incorrectly passed without AutoCAD'}
Write-Host 'R44 Desktop probe direct / launcher PASS; missing CAD host correctly rejected (no real AI client)'
$check='{"Action":"desktop_status"}' | & $engine --palette | ConvertFrom-Json
if (-not $check.ok -or $check.result -notlike '*MCP*' -or $check.result -notlike '*ChatGPT*'){throw 'Desktop diagnostic failed'}
Write-Host 'Desktop package hashes, local stdio initialize/tools/list forwarding, diagnostic PASS (not real ChatGPT/Claude client)'
foreach ($f in Get-ChildItem 'stage/Contents' -File -Recurse) {
    $relative=$f.FullName.Substring((Resolve-Path stage).Path.Length+1)
    $dest=Join-Path $bundle $relative
    if (-not (Test-Path $dest) -or (Get-FileHash $dest).Hash -ne (Get-FileHash $f.FullName).Hash) { throw "Installed file missing or wrong: $relative" }
}
if ((Get-FileHash (Join-Path $bundle 'PackageContents.xml')).Hash -ne (Get-FileHash 'stage/PackageContents.xml').Hash) { throw 'Manifest mismatch' }
$uninstaller=Get-ChildItem $root -Filter 'unins*.exe' | Select-Object -First 1
if (-not $uninstaller) {throw 'Missing uninstaller'}
$sentinel=Join-Path $root 'keep-user-file.txt'
Set-Content $sentinel 'preserve'
# Exercise repair/upgrade from deliberately stale installer-owned bytes.
# These are fixtures, not a real V0.4.2 installation.
$oldManifest=Join-Path $bundle 'PackageContents.xml'
$oldDll=Join-Path $bundle 'Contents/2023/Hnl.CadMcp.Palette.dll'
[IO.File]::WriteAllText($oldManifest,'stale-manifest-fixture')
[IO.File]::WriteAllText($oldDll,'stale-dll-fixture')
$oldManifestHash=(Get-FileHash $oldManifest).Hash
$oldDllHash=(Get-FileHash $oldDll).Hash
$secret=Join-Path $root 'private-key-fixture.txt'
Set-Content $secret 'synthetic-secret-not-an-api-key'
$write=Join-Path $root 'write.enabled'
Set-Content $write 'synthetic-permission'
$rlog=Join-Path $PWD 'dist/repair-smoke.log'
$p=Start-Process -FilePath $setup -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+$rlog+'"')) -Wait -PassThru
if ($p.ExitCode -ne 0) {throw "Repair exit $($p.ExitCode)"}
if((Get-FileHash $voiceManifest).Hash -ne $voiceHash -or (Get-Content $rlog -Raw) -notmatch "HNL Voice setup exit code: 0"){throw "Repair Voice reuse failed"}
$backup=Get-ChildItem (Join-Path $root 'backups') -Directory -Filter 'pre-inno-*' | Sort-Object Name -Descending | Select-Object -First 1
if (-not $backup) {throw 'Missing repair backup'}
if ((Get-FileHash (Join-Path $backup.FullName 'Bundle/PackageContents.xml')).Hash -ne $oldManifestHash -or (Get-FileHash (Join-Path $backup.FullName 'Bundle/Contents/2023/Hnl.CadMcp.Palette.dll')).Hash -ne $oldDllHash) {throw 'Repair backup hash mismatch'}
if ((Get-FileHash $oldManifest).Hash -ne (Get-FileHash 'stage/PackageContents.xml').Hash -or (Get-FileHash $oldDll).Hash -ne (Get-FileHash 'stage/Contents/2023/Hnl.CadMcp.Palette.dll').Hash) {throw 'Repair did not restore current payload'}
if ((Test-Path $write) -or -not (Test-Path $secret) -or (Get-ChildItem $backup.FullName -Recurse -File | Where-Object {$_.Name -eq 'private-key-fixture.txt'})) {throw 'Repair credential/permission isolation failed'}
$ulog=Join-Path $PWD 'dist/uninstall-smoke.log'
$p=Start-Process $uninstaller.FullName -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',('/LOG="'+$ulog+'"')) -Wait -PassThru
if ($p.ExitCode -ne 0) {throw "Uninstall exit $($p.ExitCode)"}
if ((Test-Path $engine) -or (Test-Path (Join-Path $bundle 'PackageContents.xml')) -or -not (Test-Path $sentinel) -or -not (Test-Path $secret) -or -not (Test-Path $backup.FullName)) {throw 'Uninstall ownership check failed'}
Write-Host 'Clean Windows install/repair/uninstall and file hash smoke PASS; NOT AutoCAD runtime'
