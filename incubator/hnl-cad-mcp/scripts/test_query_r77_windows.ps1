$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$tokens=$null;$errors=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD 'bridge.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Bridge syntax error'}
foreach($name in @('ReadMeasureValue','MetricLengthScale','EntityDetails','QueryEntities')){
 $defs=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true))
 if($defs.Count -ne 1){throw ('Missing/duplicate helper '+$name)}
 . ([scriptblock]::Create($defs[0].Extent.Text))
}
function Check($ok,$name){if(!$ok){throw $name};Write-Host "PASS $name"}
function Denied([scriptblock]$run){try{$null=& $run;return $false}catch{if($_.Exception.Message -notlike '*matching supported drawing units*'){throw};return $true}}
function Space($items){
 $ms=[pscustomobject]@{Items=@($items);Count=@($items).Count}
 $ms | Add-Member ScriptMethod Item {param($i) $this.Items[$i]}
 return $ms
}
$ms=Space @(
 [pscustomobject]@{Handle='A1';ObjectName='AcDbHatch';Layer='TRAN';Area=2000000.0},
 [pscustomobject]@{Handle='A2';ObjectName='AcDbHatch';Layer='TRAN';Area=12000000.0},
 [pscustomobject]@{Handle='A3';ObjectName='AcDbHatch';Layer='VACH';Area=14000000.0},
 [pscustomobject]@{Handle='A4';ObjectName='AcDbLine';Layer='VACH';Length=2500.0},
 [pscustomobject]@{Handle='A5';ObjectName='AcDbPolyline';Layer='VACH';Length=1000.0;Closed=$false}
)
$q=@{kind='AcDbHatch';expected_units=4;where=@(@{field='area_m2';op='gt';value=10});aggregate='area';group_by='layer';limit=1}
$r=QueryEntities $ms $q 4
Check ($r.matched -eq 2 -and $r.rows.Count -eq 1 -and $r.aggregate.groups.Count -eq 2) 'metric area group independent of page'
Check ([Math]::Abs($r.aggregate.metric_total-26) -lt 1e-9 -and $r.aggregate.complete) 'metric area total'
$q2=@{expected_units=4;where=@(@{field='length_m';op='between';value=1;upper=2.5});aggregate='length'}
$r=QueryEntities $ms $q2 4
Check ($r.matched -eq 2 -and [Math]::Abs($r.aggregate.metric_total-3.5) -lt 1e-9) 'inclusive metric length range'
Check (!$r.complete -and $r.unavailable -eq 3 -and !$r.aggregate.complete) 'unsupported measurement not zero'
$r=QueryEntities $ms @{kind='AcDbPolyline';expected_units=4;where=@(@{field='area_m2';op='eq';value=0})} 4
Check ($r.matched -eq 0 -and $r.unavailable -eq 1) 'open polyline area not zero'
Check (Denied {QueryEntities $ms $q 5}) 'changed units rejected'
$q.Remove('expected_units')
Check (Denied {QueryEntities $ms $q 4}) 'missing units rejected'
$q.expected_units=0
Check (Denied {QueryEntities $ms $q 0}) 'unitless metric rejected'
$cm=Space @([pscustomobject]@{Handle='B1';ObjectName='AcDbLine';Layer='VACH';Length=250.0})
$r=QueryEntities $cm @{expected_units=5;where=@(@{field='length_m';op='eq';value=2.5});aggregate='length'} 5
Check ($r.matched -eq 1 -and [Math]::Abs($r.aggregate.metric_total-2.5) -lt 1e-9) 'centimetre conversion'
$metres=Space @([pscustomobject]@{Handle='C1';ObjectName='AcDbHatch';Layer='TRAN';Area=12.0})
$r=QueryEntities $metres @{expected_units=6;where=@(@{field='area_m2';op='eq';value=12});aggregate='area'} 6
Check ($r.matched -eq 1 -and $r.aggregate.metric_total -eq 12) 'metre conversion'
$r=QueryEntities $ms @{kind='AcDbHatch';where=@(@{field='area';op='gt';value=10000000});aggregate='area'} 0
Check ($r.matched -eq 2 -and $null -eq $r.aggregate.metric_total) 'native units legacy preserved'
Write-Host 'R77 metric takeoff mock fixture PASS; no CAD or production engine executed'
