$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
# Parse source and define exactly the three read-only helpers; never execute outer COM bridge.
$tokens=$null;$errors=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD 'bridge.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Bridge syntax error'}
foreach($name in @('ReadMeasureValue','MetricLengthScale','QueryEntities')){
 $defs=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true))
 if($defs.Count -ne 1){throw ('Missing/duplicate helper '+$name)}
 . ([scriptblock]::Create($defs[0].Extent.Text))
}
function FakeSpace($items){
 $ms=[pscustomobject]@{Items=@($items);Count=@($items).Count}
 $ms | Add-Member ScriptMethod Item {param($i) $this.Items[$i]}
 return $ms
}
function Check($ok,$name){if(!$ok){throw $name};Write-Host "PASS $name"}
$ms=FakeSpace @(
 [pscustomobject]@{Handle='A1';ObjectName='AcDbHatch';Layer='TRAN';Area=1000000.0},
 [pscustomobject]@{Handle='A2';ObjectName='AcDbHatch';Layer='tran';Area=2000000.0},
 [pscustomobject]@{Handle='A3';ObjectName='AcDbHatch';Layer='VACH';Area=4000000.0},
 [pscustomobject]@{Handle='A4';ObjectName='AcDbLine';Layer='TRAN';Length=2500.0}
)
$r=QueryEntities $ms @{aggregate='area';group_by='layer';kind='AcDbHatch';limit=1} 4
Check ($r.rows.Count -eq 1 -and $r.matched -eq 3 -and $r.next_offset -eq 1) 'pagination independent'
Check ($r.aggregate.total -eq 7000000 -and $r.aggregate.metric_total -eq 7 -and $r.aggregate.complete) 'full area total'
$tran=@($r.aggregate.groups | Where-Object {$_.name -eq 'TRAN'})[0]
Check ($r.aggregate.groups.Count -eq 2 -and $tran.matched -eq 2 -and $tran.metric_total -eq 3 -and $tran.complete) 'case insensitive layer group'
$r=QueryEntities $ms @{aggregate='area';group_by='layer'} 4
$tran=@($r.aggregate.groups | Where-Object {$_.name -eq 'TRAN'})[0]
Check (!$r.aggregate.complete -and !$tran.complete -and $tran.unsupported -eq 1 -and $tran.measured -eq 2) 'unsupported area coverage'
$r=QueryEntities $ms @{aggregate='count';group_by='kind';offset=2;limit=1} 4
Check ($r.aggregate.total -eq 4 -and $r.aggregate.groups.Count -eq 2 -and $null -eq $r.aggregate.metric_total) 'count by kind'
$r=QueryEntities $ms @{aggregate='length';group_by='layer';kind='AcDbLine'} 0
Check ($r.aggregate.total -eq 2500 -and $null -eq $r.aggregate.groups[0].metric_total) 'unknown units'
$r=QueryEntities $ms @{aggregate='area';group_by='layer';kind='AcDbCircle'} 4
Check ($r.aggregate.groups.Count -eq 0 -and $r.aggregate.total -eq 0 -and $r.aggregate.complete) 'empty result'
$r=QueryEntities $ms @{aggregate='count';group_by='layer';handles=@('A1','FFFF')} 4
Check (!$r.complete -and !$r.aggregate.groups[0].complete) 'unobserved handle coverage'
$r=QueryEntities $ms @{aggregate='count'} 4
Check (!$r.aggregate.ContainsKey('groups') -and $r.aggregate.total -eq 4) 'legacy aggregate unchanged'
$many=@(for($i=1;$i -le 201;$i++){[pscustomobject]@{Handle=('{0:X}' -f $i);ObjectName='AcDbLine';Layer="L$i"}})
$denied=$false
try{$null=QueryEntities (FakeSpace $many) @{aggregate='count';group_by='layer'} 4}catch{if($_.Exception.Message -like '*200 groups*'){$denied=$true}else{throw}}
Check $denied 'group limit rejects partial totals'
Write-Host 'R74 mock entity grouping PASS; no AutoCAD COM or production engine executed'

# Browser context uses only fake documents; no whole bridge execution.
foreach($name in @('ReadUIContext','CheckUIContext')){
 $defs=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $name},$true))
 if($defs.Count -ne 1){throw ('Missing/duplicate helper '+$name)}
 . ([scriptblock]::Create($defs[0].Extent.Text))
}
$fakeDoc=[pscustomobject]@{FullName='C:\fixture\a.dwg';Name='a.dwg';ModelSpace=@{Count=10};ActiveLayer=@{Name='0'};Vars=@{TILEMODE=1;INSUNITS=4;DBMOD=1}}
$fakeDoc | Add-Member ScriptMethod GetVariable {param($name) $this.Vars[$name]}
$fakeApp=[pscustomobject]@{ActiveDocument=$fakeDoc;Idle=$true}
$fakeApp | Add-Member ScriptMethod GetAcadState {return @{IsQuiescent=$this.Idle}}
$before=ReadUIContext $fakeApp $fakeDoc
Check ($before.drawing -eq $fakeDoc.FullName -and $before.model_entities -eq 10 -and $before.dbmod -eq 1) 'browser context fields'
CheckUIContext $fakeApp $fakeDoc $before
foreach($field in @('drawing','insunits','tilemode','dbmod','model_entities','current_layer')){
 $changed=$before.Clone();$changed[$field]=$null
 $denied=$false;try{CheckUIContext $fakeApp $fakeDoc $changed}catch{$denied=$true}
 Check $denied ('missing browser expected '+$field)
}
$fakeDoc.ActiveLayer.Name='NEW'
$denied=$false;try{CheckUIContext $fakeApp $fakeDoc $before}catch{$denied=$true}
Check $denied 'changed browser layer'
$fakeDoc.ActiveLayer.Name='0';$fakeDoc.ModelSpace.Count=11
$denied=$false;try{CheckUIContext $fakeApp $fakeDoc $before}catch{$denied=$true}
Check $denied 'changed browser model count'
$fakeDoc.ModelSpace.Count=10;$fakeDoc.Vars.DBMOD=5
$denied=$false;try{CheckUIContext $fakeApp $fakeDoc $before}catch{$denied=$true}
Check $denied 'changed browser dirty bitmask'
$fakeDoc.Vars.DBMOD=1;$fakeDoc.Vars.TILEMODE=0
$denied=$false;try{$null=ReadUIContext $fakeApp $fakeDoc}catch{$denied=$true}
Check $denied 'browser paper space rejected'
$fakeDoc.Vars.TILEMODE=1;$fakeApp.Idle=$false
$denied=$false;try{$null=ReadUIContext $fakeApp $fakeDoc}catch{$denied=$true}
Check $denied 'busy browser CAD rejected'
Write-Host 'Browser context isolated mock PASS; no AutoCAD COM or product engine executed'
