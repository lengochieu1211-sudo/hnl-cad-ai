param([switch]$UsePrebuilt, [string]$IsccPath)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if (Test-Path -LiteralPath 'SECURITY_RELEASE_HOLD.json') { throw 'P0 security release hold: do not package or run this engine pending independent investigation.' }
if ($env:OS -ne 'Windows_NT') { throw 'Windows build host required' }
$env:GOOS='windows'; $env:GOARCH='amd64'
function RequireSuccess([string]$Label) { if ($LASTEXITCODE -ne 0) { throw "$Label failed: $LASTEXITCODE" } }
if (-not $UsePrebuilt) {
    foreach ($item in @(@{Year='2023'; API='24.2.0'}, @{Year='2024'; API='24.3.0'})) {
        if (Test-Path native/obj) { Remove-Item native/obj -Recurse -Force }
        if (Test-Path native/bin) { Remove-Item native/bin -Recurse -Force }
        dotnet build native/Hnl.CadMcp.Palette.csproj -c Release "-p:AcadApiVersion=$($item.API)" -o "native-out/$($item.Year)"
        RequireSuccess "AutoCAD $($item.Year) DLL build"
    }
}
foreach ($year in @('2023','2024')) {
    $expectedApi = if ($year -eq '2023') { '24.2.0' } else { '24.3.0' }
    $dll=Join-Path $PWD "native-out/$year/Hnl.CadMcp.Palette.dll"
    if (-not (Test-Path $dll)) { throw "Missing $year native DLL" }
    $assembly=[Reflection.AssemblyName]::GetAssemblyName($dll)
    if ($assembly.Name -ne 'Hnl.CadMcp.Palette' -or $assembly.Version.ToString() -ne '0.4.6.0') { throw "Wrong native DLL identity/version: $year" }
    $product=[System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll).ProductVersion
    if ($product -ne "0.4.6-test+acad$expectedApi") { throw "Wrong native SDK tag for AutoCAD $year : $product" }
    if ($UsePrebuilt) {
        $metaPath=Join-Path $PWD "native-out/$year/build-info.json"
        if (-not (Test-Path $metaPath)) { throw "Missing CI build metadata: $year" }
        $meta=Get-Content $metaPath -Raw | ConvertFrom-Json
        if (-not $env:GITHUB_SHA -or $meta.commit -ne $env:GITHUB_SHA -or $meta.year -ne $year -or $meta.api -ne $expectedApi -or $meta.sha256 -ne (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()) { throw "CI provenance/hash mismatch: $year" }
    }
}
python scripts/verify_branding.py
RequireSuccess 'HNL master logo verification'
python scripts/test_staging.py
RequireSuccess 'Staging regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test_preview_windows.ps1
RequireSuccess 'Standalone preview render regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test_dark_ui_windows.ps1
RequireSuccess 'Dark UI contrast regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test-local-voice-windows.ps1
RequireSuccess 'Local voice adapter regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test_session_ui_windows.ps1
RequireSuccess 'Session UI regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test_chat_memory_windows.ps1
RequireSuccess 'Chat memory regression'
powershell.exe -NoProfile -ExecutionPolicy Bypass -File scripts/test_worker_pipe_windows.ps1
RequireSuccess 'Worker cancellation and deadline regression'
go test ./...
RequireSuccess 'Go regression'
go vet ./...
RequireSuccess 'Go vet'
$env:GOOS='windows'; $env:GOARCH='amd64'; $env:CGO_ENABLED='0'
New-Item -ItemType Directory -Path build-out -Force | Out-Null
go build -trimpath -o build-out/HNL-CAD-MCP.exe .
RequireSuccess 'Engine build'
python assets/verify_resource.py build-out/HNL-CAD-MCP.exe
RequireSuccess 'Engine logo check'
python scripts/stage_installer.py --engine build-out/HNL-CAD-MCP.exe --dll2023 native-out/2023/Hnl.CadMcp.Palette.dll --dll2024 native-out/2024/Hnl.CadMcp.Palette.dll
RequireSuccess 'Stage verified native payload'
python scripts/stage_desktop.py stage/HNL-CAD-MCP.exe stage/Desktop
RequireSuccess 'Stage local Desktop connection package'
if (-not $IsccPath) {
    $IsccPath = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    if (-not (Test-Path $IsccPath)) { $cmd=Get-Command ISCC.exe -ErrorAction SilentlyContinue; if ($cmd) { $IsccPath=$cmd.Source } }
}
if (-not (Test-Path $IsccPath)) { throw 'Install Inno Setup 6 first. No professional setup EXE was produced.' }
$exe='dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R58_TEST.exe'
if (Test-Path 'dist/SHA256.txt') { Remove-Item -LiteralPath 'dist/SHA256.txt' -Force }
if (Test-Path $exe) { Remove-Item -LiteralPath $exe -Force }
& $IsccPath 'installer/HNL.CadMcp.Setup.iss'
RequireSuccess 'Inno Setup compiler'
$exe='dist/HNL_CAD_MCP_Pro_Setup_0.4.6_R58_TEST.exe'
if (-not (Test-Path $exe)) { throw 'Missing professional installer' }
python scripts/verify_setup_icon.py $exe
RequireSuccess 'Compiled Inno EXE logo gate'
$info=[System.Diagnostics.FileVersionInfo]::GetVersionInfo((Resolve-Path $exe).Path)
if ($info.FileVersion -notlike '0.4.6.0*') { throw 'Unexpected setup FileVersion' }
$hash=(Get-FileHash -Algorithm SHA256 $exe).Hash.ToLowerInvariant()
"$hash  $(Split-Path $exe -Leaf)" | Set-Content -Encoding ascii 'dist/SHA256.txt'
Write-Host "Installer compiled: $exe SHA256=$hash (NOT AutoCAD runtime verification)"
