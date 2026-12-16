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
@("SourceSHA256=$(& (Join-Path $PSScriptRoot 'Get-SourceStamp.ps1') -Root $root)","Year=$Year","Variant=$Variant","Framework=$($m.framework)","OfficialAutoCAD.NET=$($m.version)","SHA256=$((Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash)","Build=PASS","Runtime=PENDING","Install=MANUAL_NETLOAD_ONLY") | Set-Content -LiteralPath (Join-Path $out 'BUILD_INFO.txt') -Encoding UTF8
Write-Host "Build PASS. Runtime PENDING: $dll"
Write-Output $out
