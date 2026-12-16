$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$tokens=$null;$errors=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD 'bridge.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Bridge syntax error'}
foreach($name in @('ReadMeasureValue','MetricLengthScale','QueryEntities','PreviewModifyLayer')){
 $defs=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true))
 if($defs.Count -ne 1){throw ('Missing/duplicate helper '+$name)}
 . ([scriptblock]::Create($defs[0].Extent.Text))
}
function Check($ok,$name){if(!$ok){throw $name};Write-Host "PASS $name"}
function Denied([scriptblock]$run,[string]$pattern){try{$null=& $run;return $false}catch{if($_.Exception.Message -notlike $pattern){throw};return $true}}
$e1=[pscustomobject]@{Handle='A1';ObjectName='AcDbLine';Layer='TRAN'}
$e2=[pscustomobject]@{Handle='A2';ObjectName='AcDbHatch';Layer='VACH'}
$ms=[pscustomobject]@{Items=@($e1,$e2);Count=2}
$ms | Add-Member ScriptMethod Item {param($i) $this.Items[$i]}
$l1=[pscustomobject]@{Name='TRAN';Lock=$false;LayerOn=$true;Freeze=$false}
$l2=[pscustomobject]@{Name='VACH';Lock=$false;LayerOn=$true;Freeze=$false}
$layers=[pscustomobject]@{Items=@{TRAN=$l1;VACH=$l2}}
$layers | Add-Member ScriptMethod Item {param($name) $this.Items[$name]}
$q=@{target_layer='VACH';targets=@(@{handle='A1';expected_layer='TRAN'},@{handle='A2';expected_layer='VACH'})}
$r=PreviewModifyLayer $ms $layers $q 4
Check ($r.preview_only -and !$r.applied -and !$r.write_authorized -and !$r.revision_snapshot) 'advisory only'
Check ($r.would_change -eq 1 -and $r.rows.Count -eq 2 -and $r.rows[0].before_layer -eq 'TRAN' -and !$r.rows[1].would_change) 'change and no-op'
Check ($e1.Layer -eq 'TRAN' -and $e2.Layer -eq 'VACH') 'no mutation'
$q.targets[0].expected_layer='OLD'
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*identity or layer changed*') 'stale layer rejected'
$q.targets[0].expected_layer='TRAN';$q.targets[0].handle='FFFF'
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*coverage*') 'missing handle rejected'
$q.targets[0].handle='A1';$l1.Lock=$true
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*Source layer*') 'locked source rejected'
$l1.Lock=$false;$l2.Freeze=$true
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*Target layer*') 'frozen target rejected'
$l2.Freeze=$false;$l2.LayerOn=$false
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*Target layer*') 'off target rejected'
$l2.LayerOn=$true;$q.target_layer='MISSING'
Check (Denied {PreviewModifyLayer $ms $layers $q 4} '*Target layer unavailable*') 'missing target rejected'
Write-Host 'R75 advisory preview fixture PASS; no COM, CAD, or production engine executed'
