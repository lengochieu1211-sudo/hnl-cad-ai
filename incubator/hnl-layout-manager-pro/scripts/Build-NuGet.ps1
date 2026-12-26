param([Parameter(Mandatory=$true)][ValidateRange(2015,2027)][int]$Year,
      [ValidateSet('base','net8','net10')][string]$Variant='base')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$match=@(Import-Csv -LiteralPath (Join-Path $PSScriptRoot 'nuget-map.csv') | Where-Object { [int]$_.year -eq $Year -and $_.variant -eq $Variant })
if($match.Count -ne 1){throw 'Choose a listed year/runtime variant.'}
if(-not (Get-Command dotnet -ErrorAction SilentlyContinue)){throw 'Install Microsoft .NET SDK 10 x64.'}
$m=$match[0]
$out=Join-Path $root "out\nuget-$Year-$Variant-$([Guid]::NewGuid().ToString('N').Substring(0,8))"
New-Item -ItemType Directory -Path $out | Out-Null
& dotnet build (Join-Path $root 'src\HnlLayout.csproj') -c Release "-p:CadTargetFramework=$($m.framework)" "-p:CadNugetVersion=[$($m.version)]" '-p:CadPlatform=x64' -o $out | Out-Host
if($LASTEXITCODE -ne 0){throw 'Build failed; no candidate.'}
$dll=Join-Path $out 'HnlLayout.dll'
if(-not (Test-Path -LiteralPath $dll -PathType Leaf)){throw 'Missing compiled plugin.'}
$copied=@(Get-ChildItem -LiteralPath $out -Recurse -File | Where-Object {$_.Name -match '^(AcMgd|AcDbMgd|AcCoreMgd)\.dll$'})
if($copied.Count -ne 0){throw 'Autodesk binaries unexpectedly copied. Do not distribute this output.'}
# Audit actual reference SDK managed assembly names and API release.
$assets = Get-Content -LiteralPath (Join-Path $root 'src\obj\project.assets.json') -Raw | ConvertFrom-Json
$expected = (Import-Csv (Join-Path $root 'compatibility.csv') | Where-Object {[int]$_.year -eq $Year}).series
$refs=@{}
foreach($target in $assets.targets.PSObject.Properties){
  foreach($lib in $target.Value.PSObject.Properties){
    if(-not $lib.Value.compile){continue}
    foreach($entry in $lib.Value.compile.PSObject.Properties){
      $name=[IO.Path]::GetFileNameWithoutExtension($entry.Name)
      if($name -notin @('AcMgd','AcDbMgd','AcCoreMgd')){continue}
      $rel=$assets.libraries.PSObject.Properties[$lib.Name].Value.path
      foreach($folder in $assets.packageFolders.PSObject.Properties.Name){
        $file=Join-Path $folder (Join-Path $rel $entry.Name)
        if(Test-Path -LiteralPath $file -PathType Leaf){$refs[$name]=$file;break}
      }
    }
  }
}
$identities=@()
foreach($name in 'AcMgd','AcDbMgd','AcCoreMgd'){
  if(-not $refs[$name]){throw "Official SDK manifest not found: $name"}
  $env:HNL_SDK_METADATA_FILE=$refs[$name]
  $result=& "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -NonInteractive -Command '$ErrorActionPreference="Stop"; $a=[Reflection.AssemblyName]::GetAssemblyName($env:HNL_SDK_METADATA_FILE); Write-Output ($a.Name+"|R"+$a.Version.Major+"."+$a.Version.Minor+"|"+$a.Version)'
  if($LASTEXITCODE -ne 0){throw "Cannot inspect SDK metadata: $name"}
  $parts="$result".Split('|')
  if($parts.Count -ne 3 -or $parts[0] -ine $name -or $parts[1] -ne $expected){throw "Official SDK identity mismatch $result (expected $name $expected)"}
  Write-Host "Validated official SDK manifest $result"
  $identities+=$result
}
Remove-Item Env:HNL_SDK_METADATA_FILE -ErrorAction SilentlyContinue
@("SourceSHA256=$(& (Join-Path $PSScriptRoot 'Get-SourceStamp.ps1') -Root $root)","Year=$Year","Variant=$Variant","Framework=$($m.framework)","OfficialAutoCAD.NET=$($m.version)","SHA256=$((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash)","Build=PASS","Runtime=PENDING","Install=MANUAL_NETLOAD_ONLY") | Set-Content -LiteralPath (Join-Path $out 'BUILD_INFO.txt') -Encoding UTF8
Write-Host "Build PASS. Runtime PENDING: $dll"
Write-Output $out
