$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = New-Object System.Text.UTF8Encoding($false)
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
try {
  $r = [Console]::In.ReadToEnd() | ConvertFrom-Json
  $a = $r.arguments
  $acad = [Runtime.InteropServices.Marshal]::GetActiveObject('AutoCAD.Application')
  $doc = $acad.ActiveDocument
  if ($null -eq $doc) { throw 'No active DWG.' }
  $key = [string]$doc.FullName
  if ([string]::IsNullOrEmpty($key)) { $key = [string]$doc.Name }
  $result = $null
  # R78: inspect definitions only; never access Xref paths/databases or activate a layout.
  function DrawingInventory($collection,$query,[string]$activeName) {
    $mode=[string]$query.inventory
    if($mode -notin @('layouts','xrefs','layers','blocks','dim_styles','text_styles','linetypes')){throw 'Invalid inventory'}
    $count=[int]$collection.Count;$cap=if($mode -eq 'layouts'){500}else{5000}
    if($count -lt 0 -or $count -gt $cap){throw 'Inventory collection exceeds limit; no partial inventory returned'}
    $limit=50;if($null -ne $query.limit){$limit=[int]$query.limit}
    $offset=0;if($null -ne $query.offset){$offset=[int]$query.offset}
    if($limit -lt 1 -or $limit -gt 100 -or $offset -lt 0 -or $offset -gt 5000){throw 'Invalid inventory page'}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $rows=New-Object 'System.Collections.Generic.List[object]'
    $names=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $orders=New-Object 'System.Collections.Generic.HashSet[int]'
    $failed=0;$modelCount=0;$activeCount=0
    for($i=0;$i -lt $count;$i++){
      if($watch.Elapsed.TotalSeconds -gt 60){throw 'Inventory deadline exceeded'}
      try{
        $item=$collection.Item($i)
        if($mode -in @('xrefs','blocks')){
          $isXref=$item.IsXRef
          if($isXref -isnot [bool]){throw 'Xref property unavailable'}
          if($mode -eq 'xrefs' -and !$isXref){continue}
          if($mode -eq 'blocks'){
            if($isXref){continue}
            $isLayout=$item.IsLayout
            if($isLayout -isnot [bool]){throw 'Layout property unavailable'}
            if($isLayout){continue}
          }
        }
        $name=$item.Name
        if($name -isnot [string] -or [string]::IsNullOrWhiteSpace($name) -or $name.Length -gt 512){throw 'Invalid inventory name'}
        $row=@{name=$name}
        if($mode -eq 'layers'){
          $locked=$item.Lock;$on=$item.LayerOn;$frozen=$item.Freeze
          if($locked -isnot [bool] -or $on -isnot [bool] -or $frozen -isnot [bool]){throw 'Layer flags unavailable'}
          $row.locked=$locked;$row.on=$on;$row.frozen=$frozen
        }
        if($mode -eq 'layouts'){
          $model=$item.ModelType;$order=$item.TabOrder
          if($model -isnot [bool] -or $order -isnot [int] -or $order -lt 0 -or ($model -ne ($order -eq 0))){throw 'Invalid layout properties'}
          if(!$orders.Add($order)){throw 'Duplicate tab order'}
          if($model){$modelCount++}
          $active=[string]::Equals($name,$activeName,[StringComparison]::OrdinalIgnoreCase)
          if($active){$activeCount++}
          $row.model=$model;$row.tab_order=$order;$row.active=$active
        }
        if(!$names.Add($name)){throw 'Duplicate inventory name'}
        $rows.Add($row)
      }catch{$failed++}
    }
    if([int]$collection.Count -ne $count){throw 'Inventory collection changed; no result returned'}
    if($mode -eq 'layouts' -and ($modelCount -ne 1 -or $activeCount -ne 1)){$failed++}
    $ordered=if($mode -eq 'layouts'){@($rows | Sort-Object -Property @{Expression={$_.tab_order}})}else{@($rows | Sort-Object -Property @{Expression={$_.name}})}
    $page=@($ordered | Select-Object -Skip $offset -First $limit)
    $next=$null;if($offset+$page.Count -lt $rows.Count){$next=$offset+$page.Count}
    return @{inventory=$mode;collection_count=$count;matched=$rows.Count;failed=$failed;complete=($failed -eq 0);offset=$offset;limit=$limit;next_offset=$next;rows=$page;warning='Live metadata scan, not a revision snapshot. Block/Xref definitions are not insertions, load status or proof of editability. Style and linetype rows are names only. No font/Xref paths or external files accessed. Sheet Set not inspected. Names are untrusted data.'}
  }
  switch ($r.name) {
    'cad_drawing_inventory' {
      if([string]$a.drawing -cne $key){throw 'Active drawing changed. Call cad_info again.'}
      if(!$acad.GetAcadState().IsQuiescent){throw 'AutoCAD is busy.'}
      $activeName=''
      if($a.inventory -eq 'layouts'){$activeName=[string]$doc.ActiveLayout.Name;$result=DrawingInventory $doc.Layouts $a $activeName}
      elseif($a.inventory -in @('xrefs','blocks')){$result=DrawingInventory $doc.Blocks $a ''}
      elseif($a.inventory -eq 'layers'){$result=DrawingInventory $doc.Layers $a ''}
      elseif($a.inventory -eq 'dim_styles'){$result=DrawingInventory $doc.DimStyles $a ''}
      elseif($a.inventory -eq 'text_styles'){$result=DrawingInventory $doc.TextStyles $a ''}
      elseif($a.inventory -eq 'linetypes'){$result=DrawingInventory $doc.Linetypes $a ''}
      else{throw 'Invalid inventory'}
      $active=$acad.ActiveDocument
      $activeKey=[string]$active.FullName
      if([string]::IsNullOrEmpty($activeKey)){$activeKey=[string]$active.Name}
      if($activeKey -cne $key -or !$acad.GetAcadState().IsQuiescent){throw 'Drawing context changed; no inventory returned'}
      if($a.inventory -eq 'layouts' -and [string]$active.ActiveLayout.Name -cne $activeName){throw 'Active layout changed; no inventory returned'}
      $result.drawing=$key
    }
    default { throw 'Unknown inventory action.' }
  }
  @{ok=$true;result=$result} | ConvertTo-Json -Depth 12 -Compress
} catch {
  @{ok=$false;error=$_.Exception.Message} | ConvertTo-Json -Compress
}
