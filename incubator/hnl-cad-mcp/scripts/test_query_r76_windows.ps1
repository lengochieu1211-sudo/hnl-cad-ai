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
$e1=[pscustomobject]@{Handle='A1';ObjectName='AcDbText';Layer='T';TextString='fixture %<field>%'}
$e2=[pscustomobject]@{Handle='A2';ObjectName='AcDbMText';Layer='T';TextString='fixture\Pline'}
$e3=[pscustomobject]@{Handle='A3';ObjectName='AcDbBlockReference';Layer='T';HasAttributes=$true;Items=@(
 [pscustomobject]@{Invisible=$false;TagString='ID';TextString='TC01'},
 [pscustomobject]@{Invisible=$true;TagString='HIDDEN';TextString='hidden fixture'}
)}
$e3 | Add-Member ScriptMethod GetAttributes {return $this.Items}
$ms=[pscustomobject]@{Items=@($e1,$e2,$e3);Count=3}
$ms | Add-Member ScriptMethod Item {param($i) $this.Items[$i]}
$r=QueryEntities $ms @{handles=@('A1','A2')} 4
Check (!$r.rows[0].ContainsKey('details')) 'default metadata only'
$r=QueryEntities $ms @{handles=@('A1','A2');details='text'} 4
Check ($r.details.complete -and $r.rows[0].details.raw_text -ceq $e1.TextString) 'raw field string not evaluated'
Check ($r.rows[1].details.raw_text -ceq $e2.TextString) 'raw MText preserved'
$r=QueryEntities $ms @{handles=@('A1','A2');details='text';limit=1;offset=1} 4
Check ($r.rows.Count -eq 1 -and $r.rows[0].handle -eq 'A2' -and $r.details.scope -eq 'page only') 'page only details'
$r=QueryEntities $ms @{handles=@('A3');details='attributes'} 4
Check ($r.details.complete -and $r.rows[0].details.attributes.Count -eq 1 -and $r.rows[0].details.hidden -eq 1) 'visible editable ATT only'
Check ($r.rows[0].details.attributes[0].tag -eq 'ID' -and $r.rows[0].details.attributes[0].raw_text -eq 'TC01') 'ATT tag and value'
$r=QueryEntities $ms @{handles=@('A3');details='text'} 4
Check (!$r.details.complete -and $r.rows[0].details.status -eq 'not_applicable') 'inapplicable detail'
$e1.TextString='x'*513
$r=QueryEntities $ms @{handles=@('A1');details='text'} 4
Check (!$r.details.complete -and $r.rows[0].details.status -eq 'over_limit' -and !$r.rows[0].details.ContainsKey('raw_text')) 'oversize text not returned'
$e1.TextString=$null
$r=QueryEntities $ms @{handles=@('A1');details='text'} 4
Check ($r.details.failed -eq 1 -and !$r.details.complete) 'unavailable text'
$r=QueryEntities $ms @{handles=@('A3','FFFF');details='attributes'} 4
Check (!$r.details.complete -and !$r.complete) 'missing handle coverage'
$e3.Items=@(for($i=0;$i -lt 17;$i++){[pscustomobject]@{Invisible=$false;TagString='ID';TextString='x'}})
$r=QueryEntities $ms @{handles=@('A3');details='attributes'} 4
Check ($r.rows[0].details.status -eq 'over_limit' -and !$r.rows[0].details.ContainsKey('attributes')) 'attribute count cap'
Write-Host 'R76 bounded details fixture PASS; synthetic data only'
