param(
    [Parameter(Mandatory=$true)][ValidateRange(2013,2027)][int]$Year,
    [string]$AcadDir,
    [switch]$UpdatedNet10
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not $AcadDir){ $AcadDir=Join-Path $env:ProgramFiles "Autodesk\AutoCAD $Year" }
$AcadDir=(Resolve-Path -LiteralPath $AcadDir).Path
$entry=Import-Csv (Join-Path $root 'compatibility.csv') | Where-Object { [int]$_.year -eq $Year }
$tfm=$entry.framework
if($UpdatedNet10){ if(-not $entry.updatedFramework){throw 'UpdatedNet10 applies only to AutoCAD 2025/2026 updates.'}; $tfm=$entry.updatedFramework }
foreach($f in 'AcMgd.dll','AcDbMgd.dll','AcCoreMgd.dll'){
    if(-not (Test-Path -LiteralPath (Join-Path $AcadDir $f) -PathType Leaf)){throw "Missing $f in $AcadDir"}
}
$expected=$entry.series.Substring(1).Split('.')
$v=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $AcadDir 'AcMgd.dll'))
if($v.FileMajorPart -ne [int]$expected[0] -or $v.FileMinorPart -ne [int]$expected[1]){throw "SDK major/minor mismatch: $($v.FileVersion); expected $($entry.series). Verify the correct installed DLLs."}
if(-not (Get-Command dotnet -ErrorAction SilentlyContinue)){throw 'Install the .NET 10 SDK (x64) for the build toolchain.'}
$buildRoot=Join-Path $root ('out\'+$Year+'-'+$tfm+'-'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,6))
$bundle=Join-Path $buildRoot 'HNL.LayoutManager.bundle'
$dest=Join-Path $bundle 'Contents\Windows'
New-Item -ItemType Directory -Path $dest -Force | Out-Null
$proj=Join-Path $root 'src\HnlLayout.csproj'
# No CAD DLL is copied. Build references the user's actual CAD installation.
& dotnet build $proj -c Release "-p:CadTargetFramework=$tfm" "-p:AcadDir=$AcadDir" '-p:CadPlatform=x64' -o $dest | Out-Host
if($LASTEXITCODE -ne 0){throw 'Build FAILED; do not install this directory.'}
$dll=Join-Path $dest 'HnlLayout.dll'
if(-not (Test-Path -LiteralPath $dll -PathType Leaf)){throw 'No HnlLayout.dll produced.'}
foreach($f in 'AcMgd.dll','AcDbMgd.dll','AcCoreMgd.dll'){if(Test-Path (Join-Path $dest $f)){throw 'Unexpected Autodesk runtime copy; package blocked.'}}
# Exact release gate. 2025/2026 NET8 vs NET10 cannot be selected by series alone: install only one chosen variant per year.
$series=$entry.series
$xml=@"
<?xml version="1.0" encoding="utf-8"?>
<ApplicationPackage SchemaVersion="1.0" AutodeskProduct="AutoCAD" Name="HNL Tool Layout Manager" AppVersion="2.2.0" ProductCode="{E4575419-2674-4560-8DBA-36D89A001CA8}" UpgradeCode="{89E5C837-7C0A-4E6D-8A26-8118452C0D62}" Description="HNL Layout Manager TEST">
  <CompanyDetails Name="HNL Tool" />
  <Components>
    <RuntimeRequirements OS="Win64" Platform="AutoCAD" SeriesMin="$series" SeriesMax="$series" />
    <ComponentEntry AppName="HNL Layout Manager" Version="2.2.0" ModuleName="./Contents/Windows/HnlLayout.dll" AppType=".Net" LoadOnAutoCADStartup="True" LoadOnCommandInvocation="True" LoadOnAppearance="True">
      <Commands GroupName="HNL_LAYOUT"><Command Global="LTO" Local="LTO" /><Command Global="LMP" Local="LMP" /></Commands>
    </ComponentEntry>
  </Components>
</ApplicationPackage>
"@
$xml | Set-Content -LiteralPath (Join-Path $bundle 'PackageContents.xml') -Encoding UTF8
$hash=(Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash
@("SourceSHA256=$(& (Join-Path $PSScriptRoot 'Get-SourceStamp.ps1') -Root $root)","Year=$Year","Framework=$tfm","CADReference=$AcadDir","CADFileVersion=$($v.FileVersion)","DLL_SHA256=$hash","Build=PASS","Runtime=PENDING","Install=MANUAL_ONLY") | Set-Content -LiteralPath (Join-Path $buildRoot 'BUILD_INFO.txt') -Encoding UTF8
Write-Host "Build PASS (runtime untested). DLL: $dll"
Write-Host 'Use NETLOAD on a copied test DWG first. Do not load the legacy LTO Lisp simultaneously.'

Write-Output $bundle
