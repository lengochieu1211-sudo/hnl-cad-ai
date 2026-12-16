$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$tokens=$null;$errors=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PWD 'inventory_bridge.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Bridge syntax error'}
$defs=@($ast.FindAll({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'DrawingInventory'},$true))
if($defs.Count -ne 1){throw 'Missing inventory helper'}
. ([scriptblock]::Create($defs[0].Extent.Text))
function Check($ok,$name){if(!$ok){throw $name};Write-Host "PASS $name"}
function Collection($items){
 $ms=[pscustomobject]@{Items=@($items);Count=@($items).Count}
 $ms | Add-Member ScriptMethod Item {param($i) $this.Items[$i]}
 return $ms
}
$l=Collection @(
 [pscustomobject]@{Name='S02';ModelType=$false;TabOrder=2},
 [pscustomobject]@{Name='Model';ModelType=$true;TabOrder=0},
 [pscustomobject]@{Name='S01';ModelType=$false;TabOrder=1}
)
$r=DrawingInventory $l @{inventory='layouts'} 'S01'
Check ($r.complete -and $r.matched -eq 3 -and $r.rows[0].model -and $r.rows[1].active -and !$r.rows[2].active) 'model and active layout'
Check ($r.rows[0].tab_order -eq 0 -and $r.rows[1].tab_order -eq 1 -and $r.rows[2].tab_order -eq 2) 'tab order sorting'
$r=DrawingInventory $l @{inventory='layouts';limit=1;offset=1} 'S01'
Check ($r.rows.Count -eq 1 -and $r.rows[0].name -eq 'S01' -and $r.matched -eq 3 -and $r.next_offset -eq 2) 'layout pagination'
$r=DrawingInventory $l @{inventory='layouts'} 'missing'
Check (!$r.complete) 'unknown active layout'
$l.Items[0].TabOrder=1
$r=DrawingInventory $l @{inventory='layouts'} 'S01'
Check (!$r.complete -and $r.failed -gt 0) 'duplicate order incomplete'
$b=Collection @(
 [pscustomobject]@{Name='Ordinary';IsXRef=$false},
 [pscustomobject]@{Name='ARCH';IsXRef=$true;Path='fixture-only-private-path'},
 [pscustomobject]@{Name='MEP';IsXRef=$true}
)
$r=DrawingInventory $b @{inventory='xrefs'} ''
Check ($r.complete -and $r.matched -eq 2 -and $r.collection_count -eq 3) 'xref definitions only'
Check (($r | ConvertTo-Json -Depth 8) -notmatch 'fixture-only-private-path') 'xref path omitted'
$b.Items[0].IsXRef=$null
$r=DrawingInventory $b @{inventory='xrefs'} ''
Check (!$r.complete -and $r.failed -eq 1 -and $r.matched -eq 2) 'unknown xref type incomplete'
$r=DrawingInventory (Collection @()) @{inventory='xrefs'} ''
Check ($r.complete -and $r.matched -eq 0 -and $r.rows.Count -eq 0) 'empty xrefs'
$big=[pscustomobject]@{Count=501}
$denied=$false;try{$null=DrawingInventory $big @{inventory='layouts'} ''}catch{if($_.Exception.Message -like '*exceeds limit*'){$denied=$true}else{throw}}
Check $denied 'oversize layout collection rejected'
Check ($l.Items[1].Name -eq 'Model' -and $b.Items[1].Path -eq 'fixture-only-private-path') 'no mutation'
Write-Host 'R78 layout/xref fixture PASS; no COM, external path access or product engine'

# R104: same read-only helper, synthetic collections only.
$layers=Collection @(
 [pscustomobject]@{Name='VACH';Lock=$true;LayerOn=$true;Freeze=$false},
 [pscustomobject]@{Name='TRAN';Lock=$false;LayerOn=$false;Freeze=$true}
)
$r=DrawingInventory $layers @{inventory='layers';limit=1} ''
Check ($r.complete -and $r.matched -eq 2 -and $r.next_offset -eq 1 -and $r.rows[0].name -eq 'TRAN' -and !$r.rows[0].locked -and !$r.rows[0].on -and $r.rows[0].frozen) 'R104 layer flags and pagination'
$r=DrawingInventory $layers @{inventory='layers';offset=1} ''
Check ($r.complete -and $r.rows[0].name -eq 'VACH' -and $r.rows[0].locked -and $r.rows[0].on -and !$r.rows[0].frozen -and $null -eq $r.next_offset) 'R104 layer second page'
$layers.Items[0].Lock=$null
$r=DrawingInventory $layers @{inventory='layers'} ''
Check (!$r.complete -and $r.failed -eq 1 -and $r.matched -eq 1) 'R104 missing layer flag not assumed false'
$blocks=Collection @(
 [pscustomobject]@{Name='BLOCK_A';IsXRef=$false;IsLayout=$false},
 [pscustomobject]@{Name='*U12';IsXRef=$false;IsLayout=$false},
 [pscustomobject]@{Name='*Model_Space';IsXRef=$false;IsLayout=$true},
 [pscustomobject]@{Name='ARCH';IsXRef=$true;IsLayout=$false;Path='fixture-private-path'}
)
$r=DrawingInventory $blocks @{inventory='blocks'} ''
Check ($r.complete -and $r.matched -eq 2 -and $r.collection_count -eq 4 -and @($r.rows|Where-Object {$_.name -eq '*U12'}).Count -eq 1) 'R104 block definitions exclude layout and Xref'
Check (($r|ConvertTo-Json -Depth 8) -notmatch 'fixture-private-path|\*Model_Space') 'R104 no external path or layout row'
$blocks.Items[0].IsLayout=$null
$r=DrawingInventory $blocks @{inventory='blocks'} ''
Check (!$r.complete -and $r.failed -eq 1 -and $r.matched -eq 1) 'R104 unknown block classification'
foreach($mode in @('dim_styles','text_styles','linetypes')){
 $styles=Collection @([pscustomobject]@{Name='Standard';FontFile='fixture-private-font';Description='fixture-private-description'},[pscustomobject]@{Name='HNL'})
 $r=DrawingInventory $styles @{inventory=$mode;limit=1} ''
 Check ($r.complete -and $r.matched -eq 2 -and $r.rows[0].name -eq 'HNL' -and $r.next_offset -eq 1) "R104 $mode paginated names"
 $r=DrawingInventory $styles @{inventory=$mode} ''
 Check (($r|ConvertTo-Json -Depth 8) -notmatch 'fixture-private-font|fixture-private-description') "R104 $mode names only"
}
$dupes=Collection @([pscustomobject]@{Name='HNL'},[pscustomobject]@{Name='hnl'})
$r=DrawingInventory $dupes @{inventory='text_styles'} ''
Check (!$r.complete -and $r.failed -eq 1 -and $r.matched -eq 1) 'R104 duplicate style name incomplete'
$denied=$false;try{$null=DrawingInventory ([pscustomobject]@{Count=5001}) @{inventory='dim_styles'} ''}catch{if($_.Exception.Message -like '*exceeds limit*'){$denied=$true}else{throw}}
Check $denied 'R104 oversized collection rejected'
Check ($blocks.Items[3].Path -eq 'fixture-private-path' -and $layers.Items[1].Freeze -eq $true) 'R104 no mutation'
Write-Host 'R104 inventory synthetic collection checks PASS; no COM or actual AutoCAD'
