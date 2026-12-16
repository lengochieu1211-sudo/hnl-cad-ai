param([ValidateRange(2013,2027)][int]$Year=2023,[string]$AcadDir,
      [ValidateSet('auto','net8','net10')][string]$Runtime='auto')
$ErrorActionPreference='Stop'
if(-not $AcadDir){$AcadDir=Join-Path $env:ProgramFiles "Autodesk\AutoCAD $Year"}
$AcadDir=(Resolve-Path -LiteralPath $AcadDir).Path
$updated=$false
if($Year -in 2025,2026){
    if($Runtime -eq 'auto'){
        $cfg=Join-Path $AcadDir 'acad.runtimeconfig.json'
        if(-not(Test-Path -LiteralPath $cfg)){throw 'Cannot identify CAD runtime. Specify -Runtime net8 or net10 after checking the installed update.'}
        $raw=Get-Content -LiteralPath $cfg -Raw | ConvertFrom-Json
        $versions=@($raw.runtimeOptions.framework)+@($raw.runtimeOptions.frameworks)+@($raw.runtimeOptions.includedFrameworks)
        $majors=@($versions | Where-Object {$_ -and $_.name -in @('Microsoft.NETCore.App','Microsoft.WindowsDesktop.App')} | ForEach-Object {([version]$_.version).Major} | Select-Object -Unique)
        if($majors.Count -ne 1 -or $majors[0] -notin 8,10){throw 'Ambiguous CAD runtime. Verify the installed update and use -Runtime net8 or net10.'}
        $Runtime='net'+$majors[0]
    }
    $updated=$Runtime -eq 'net10'
} elseif($Runtime -ne 'auto'){throw 'Runtime override applies to 2025/2026 only.'}
& (Join-Path $PSScriptRoot 'Build.ps1') -Year $Year -AcadDir $AcadDir -UpdatedNet10:$updated
