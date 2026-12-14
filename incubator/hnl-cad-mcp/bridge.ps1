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
  switch ($r.name) {
    'cad_info' {
      $result = @{drawing=$key;version=[string]$acad.Version;model_entities=[int]$doc.ModelSpace.Count;current_layer=[string]$doc.ActiveLayer.Name;insunits=[int]$doc.GetVariable('INSUNITS');space='ModelSpace';coordinates='WCS drawing units'}
    }
    'cad_layers' {
      $ls = @(); $count = [int]$doc.Layers.Count
      for ($i=0; $i -lt [Math]::Min($count,300); $i++) { $l=$doc.Layers.Item($i); $ls += @{name=[string]$l.Name;color=[int]$l.Color;locked=[bool]$l.Lock;on=[bool]$l.LayerOn} }
      $result = @{drawing=$key;total=$count;layers=$ls}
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
