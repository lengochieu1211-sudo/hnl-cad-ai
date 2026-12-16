$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
foreach($name in @('dotnet','python','go')) {
    if(-not (Get-Command $name -ErrorAction SilentlyContinue)) { throw "Missing $name on BUILD machine." }
}
# Never use the whole out tree: a previous failed/old build must not contaminate this package.
$out = & (Join-Path $PSScriptRoot 'Build-NuGet.ps1') -Year 2023 -Variant base
if(-not $out -or @($out).Count -ne 1 -or -not (Test-Path -LiteralPath $out -PathType Container)) { throw 'Expected one fresh build output.' }
$release=Join-Path $root ('release-2023-'+[Guid]::NewGuid().ToString('N').Substring(0,8))
& python (Join-Path $PSScriptRoot 'Pack-Offline.py') --artifacts $out --out $release
if($LASTEXITCODE -ne 0){throw 'Packaging failed.'}
$exe=@(Get-ChildItem -LiteralPath $release -Filter '*.exe' -File)
if($exe.Count -ne 1){throw 'Expected one installer.'}
Write-Host "CAD 2023 PARTIAL TEST (runtime pending): $($exe[0].FullName)"
