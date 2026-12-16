param([Parameter(Mandatory=$true)][string]$Map)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$items=@(Import-Csv -LiteralPath $Map)
if($items.Count -eq 0){throw 'Empty build map.'}
$years=@($items | ForEach-Object { [int]$_.Year })
if(@($years | Select-Object -Unique).Count -ne $years.Count){throw 'Use only one runtime variant per AutoCAD year in one bundle.'}
$built=@()
foreach($item in $items){
    if($item.UpdatedNet10 -notin @('true','false','')){throw 'UpdatedNet10 must be true or false.'}
    $built += & (Join-Path $PSScriptRoot 'Build.ps1') -Year ([int]$item.Year) -AcadDir $item.AcadDir -UpdatedNet10:($item.UpdatedNet10 -eq 'true')
}
$out=Join-Path $root ('out\Matrix-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,6))
$bundle=Join-Path $out 'HNL.LayoutManager.bundle'
New-Item -ItemType Directory -Path (Join-Path $bundle 'Contents') -Force | Out-Null
[xml]$manifest=Get-Content -LiteralPath (Join-Path $built[0] 'PackageContents.xml') -Raw
$pkg=$manifest.DocumentElement
@($pkg.SelectNodes('Components')) | ForEach-Object { [void]$pkg.RemoveChild($_) }
for($i=0;$i -lt $items.Count;$i++){
    $year=$years[$i];$source=$built[$i]
    [xml]$one=Get-Content -LiteralPath (Join-Path $source 'PackageContents.xml') -Raw
    $component=$manifest.ImportNode($one.DocumentElement.SelectSingleNode('Components'),$true)
    $component.SelectSingleNode('ComponentEntry').SetAttribute('ModuleName',"./Contents/$year/Windows/HnlLayout.dll")
    $target=Join-Path $bundle "Contents\$year"
    New-Item -ItemType Directory -Path $target | Out-Null
    Copy-Item -LiteralPath (Join-Path $source 'Contents\Windows') -Destination $target -Recurse
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $source) 'BUILD_INFO.txt') -Destination (Join-Path $out "BUILD_$year.txt")
    [void]$pkg.AppendChild($component)
}
$manifest.Save((Join-Path $bundle 'PackageContents.xml'))
Write-Host "Matrix built: $bundle. Runtime tests still required. Do not install multiple variants of the same year."
