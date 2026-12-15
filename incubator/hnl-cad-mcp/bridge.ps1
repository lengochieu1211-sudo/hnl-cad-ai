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
  function Point($p) { return ,([double[]]@([double]$p[0],[double]$p[1],0.0)) }
  function CheckWrite {
    $flag = Join-Path $env:LOCALAPPDATA 'HNL\CAD MCP Pro\write.enabled'
    if (!(Test-Path -LiteralPath $flag)) { throw 'Run HNLMCPON in AutoCAD to allow editing for 30 minutes.' }
    $f = Get-Item -LiteralPath $flag
    $age = ((Get-Date).ToUniversalTime() - $f.LastWriteTimeUtc).TotalMinutes
    if ($age -lt 0 -or $age -gt 30) { throw 'Write authorization expired. Run HNLMCPON again.' }
    $authorized = (Get-Content -LiteralPath $flag -Raw -Encoding Default).TrimEnd("`r","`n")
    $authorizedUtf8 = (Get-Content -LiteralPath $flag -Raw -Encoding UTF8).TrimEnd("`r","`n")
    if ($authorized -cne $key -and $authorizedUtf8 -cne $key) { throw 'Authorization belongs to a different drawing. Run HNLMCPON in the target DWG.' }
    if ([string]$a.drawing -cne $key) { throw 'Active drawing changed. Call cad_info again.' }
    if (!$acad.GetAcadState().IsQuiescent) { throw 'AutoCAD is busy. Finish the active command.' }
    if ($null -ne $a.expected_units -and [int]$doc.GetVariable('INSUNITS') -ne [int]$a.expected_units) { throw 'Drawing units changed. Create a new plan.' }
    if ([int]$doc.GetVariable('TILEMODE') -ne 1) { throw 'Switch to Model space before editing.' }
  }
  # Read-only aggregation, independent of the COM write authorization.
  function MeasureLayer($ms, [string]$layerName, [string]$measure, [bool]$hatchOnly, [int]$units) {
    $count=[int]$ms.Count
    if($count -gt 25000){throw 'Model exceeds 25000 direct entities for MCP measurement; use native Palette for large DWG. No partial total returned.'}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $matched=0; $measured=0; $unsupported=0; $failed=0; $filtered=0; $total=0.0; $groups=@{}
    for($i=0;$i -lt $count;$i++){
      if($watch.Elapsed.TotalSeconds -gt 60){throw 'Layer measurement deadline exceeded; no partial total returned.'}
      try {
        $e=$ms.Item($i)
        if(-not [string]::Equals([string]$e.Layer,$layerName,[StringComparison]::OrdinalIgnoreCase)){continue}
        $matched++
        $kind=[string]$e.ObjectName
        if($hatchOnly -and $kind -ne 'AcDbHatch'){$filtered++;continue}
        $v=0.0
        if($measure -eq 'count'){$v=1.0}
        elseif($measure -eq 'area'){
          if($kind -in @('AcDbHatch','AcDbRegion','AcDbCircle')){$v=[double]$e.Area}
          elseif($kind -in @('AcDbPolyline','AcDb2dPolyline','AcDbEllipse','AcDbSpline') -and [bool]$e.Closed){$v=[double]$e.Area}
          else{$unsupported++;continue}
        }elseif($measure -eq 'length'){
          switch($kind){
            {$_ -in @('AcDbLine','AcDbPolyline','AcDb2dPolyline','AcDb3dPolyline')} {$v=[double]$e.Length;break}
            'AcDbArc' {$v=[double]$e.ArcLength;break}
            'AcDbCircle' {$v=[double]$e.Circumference;break}
            default {$unsupported++;continue}
          }
          if($kind -notin @('AcDbLine','AcDbPolyline','AcDb2dPolyline','AcDb3dPolyline','AcDbArc','AcDbCircle')){continue}
        }else{throw 'Invalid measurement'}
        if([double]::IsNaN($v) -or [double]::IsInfinity($v) -or $v -lt 0){$failed++;continue}
        $next=$total+$v
        if([double]::IsInfinity($next)){throw 'Measurement overflow'}
        $total=$next;$measured++
        if(-not $groups.ContainsKey($kind)){$groups[$kind]=@{count=0;sum=0.0}}
        $groups[$kind].count++;$groups[$kind].sum+=$v
      } catch {$failed++}
    }
    if([int]$ms.Count -ne $count){throw 'Model changed during measurement. No total returned.'}
    $metric=$null;$metricUnit=$null
    if($measure -ne 'count' -and $units -in @(4,6)){
      $factor=1.0
      if($units -eq 4){if($measure -eq 'area'){$factor=0.000001}else{$factor=0.001}}
      $metric=$total*$factor
      if($measure -eq 'area'){$metricUnit='m2'}else{$metricUnit='m'}
    }
    return @{layer=$layerName;measure=$measure;hatch_only=$hatchOnly;insunits=$units;model_entities=$count;matched=$matched;measured=$measured;unsupported=$unsupported;failed=$failed;filtered=$filtered;total=$total;metric_total=$metric;metric_unit=$metricUnit;groups=$groups;complete=($failed -eq 0 -and $unsupported -eq 0);scope='direct ModelSpace only';warning='Sum of individual entities, not geometric union; overlap and hatch boundaries may double count. No nested block or Xref geometry. Counts include direct references only.'}
  }
  switch ($r.name) {
    'cad_info' {
      $result = @{drawing=$key;version=[string]$acad.Version;model_entities=[int]$doc.ModelSpace.Count;current_layer=[string]$doc.ActiveLayer.Name;insunits=[int]$doc.GetVariable('INSUNITS');space='ModelSpace';coordinates='WCS drawing units'}
    }
    'cad_layers' {
      $ls = @(); $count = [int]$doc.Layers.Count
      for ($i=0; $i -lt [Math]::Min($count,300); $i++) { $l=$doc.Layers.Item($i); $ls += @{name=[string]$l.Name;color=[int]$l.Color;locked=[bool]$l.Lock;on=[bool]$l.LayerOn} }
      $result = @{drawing=$key;total=$count;layers=$ls}
    }
    'cad_measure_layer' {
      if([string]$a.drawing -cne $key){throw 'Active drawing changed. Call cad_info again.'}
      if(!$acad.GetAcadState().IsQuiescent){throw 'AutoCAD is busy. Finish the active command.'}
      $units=[int]$doc.GetVariable('INSUNITS')
      $layer=$doc.Layers.Item([string]$a.layer)
      if(-not [string]::Equals([string]$layer.Name,[string]$a.layer,[StringComparison]::OrdinalIgnoreCase)){throw 'Exact layer not found.'}
      $result=MeasureLayer $doc.ModelSpace ([string]$layer.Name) ([string]$a.measure) ([bool]$a.hatch_only) $units
      $active=$acad.ActiveDocument
      $activeKey=[string]$active.FullName
      if([string]::IsNullOrEmpty($activeKey)){$activeKey=[string]$active.Name}
      if($activeKey -cne $key -or [int]$active.GetVariable('INSUNITS') -ne $units -or !$acad.GetAcadState().IsQuiescent){throw 'Drawing context changed during read. No total returned.'}
      $result.drawing=$key
    }
    'cad_draw' {
      CheckWrite
      $ms = $doc.ModelSpace
      $layer = $doc.ActiveLayer
      if ($a.layer) { $layer = $doc.Layers.Item([string]$a.layer) }
      if ($layer.Lock -or !$layer.LayerOn -or $layer.Freeze) { throw 'Target layer is locked, off or frozen.' }
      # Preflight all geometry in Go; rollback newly-created entities on COM failure.
      $made = New-Object 'System.Collections.Generic.List[object]'
      $handles = @(); $mark = $false
      try {
        $doc.StartUndoMark(); $mark=$true
        foreach ($s in $a.shapes) {
          $e=$null
          switch ($s.kind) {
            'line' { $e=$ms.AddLine((Point $s.start),(Point $s.end)) }
            'circle' { $e=$ms.AddCircle((Point $s.center),[double]$s.radius) }
            'rectangle' {
              $x=[double]$s.start[0];$y=[double]$s.start[1];$xx=[double]$s.end[0];$yy=[double]$s.end[1]
              $e=$ms.AddLightWeightPolyline([double[]]@($x,$y,$xx,$y,$xx,$yy,$x,$yy))
              $made.Add($e); $e.Closed=$true
            }
            'polyline' {
              $xy=New-Object 'System.Collections.Generic.List[double]'
              foreach ($p in $s.points) { $xy.Add([double]$p[0]);$xy.Add([double]$p[1]) }
              $e=$ms.AddLightWeightPolyline($xy.ToArray());$made.Add($e);$e.Closed=[bool]$s.closed
            }
            'text' { $e=$ms.AddText([string]$s.text,(Point $s.position),[double]$s.height) }
          }
          if ($s.kind -ne 'rectangle' -and $s.kind -ne 'polyline') { $made.Add($e) }
          $e.Layer=[string]$layer.Name; $e.Update(); $handles += [string]$e.Handle
        }
      } catch {
        $cause=$_.Exception.Message; $failed=0
        for ($j=$made.Count-1;$j -ge 0;$j--) { try { $made[$j].Delete() } catch { $failed++ } }
        throw "Drawing failed: $cause. Cleanup failures: $failed. Inspect DWG / UNDO if needed."
      } finally { if ($mark) { $doc.EndUndoMark() } }
      $result=@{drawing=$key;created=$handles.Count;handles=$handles;layer=[string]$layer.Name;saved=$false}
    }
    default { throw 'Unknown action.' }
  }
  @{ok=$true;result=$result} | ConvertTo-Json -Depth 12 -Compress
} catch {
  @{ok=$false;error=$_.Exception.Message} | ConvertTo-Json -Compress
}
