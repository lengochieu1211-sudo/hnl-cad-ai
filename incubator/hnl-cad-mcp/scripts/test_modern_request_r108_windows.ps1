$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if($PSVersionTable.PSEdition -ne 'Core'){throw 'Modern PowerShell required'}
Write-Host ("R108 isolated runtime: "+[System.Runtime.InteropServices.RuntimeInformation]::FrameworkDescription)
$a=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModernWireR107.cs'),[Text.Encoding]::UTF8)
$b=[IO.File]::ReadAllText((Join-Path $PWD 'fixtures/ModernRequestR108.cs'),[Text.Encoding]::UTF8)
$b=$b -replace '(?m)^using [^;]+;\r?\n',''
Add-Type -TypeDefinition ("using System.Collections; "+$a+$b)
[Hnl.CadMcp.ModernRequestRegressionR108]::Run()
$tmp=[IO.Path]::GetTempFileName()
try{
 [IO.File]::WriteAllBytes($tmp,[Hnl.CadMcp.ModernRequestRegressionR108]::DemoBytes())
 $env:HNL_R108_SYNTHETIC_REQUEST=$tmp
 go test -count=1 -v -run '^TestModernRequestInteropR108$' .
 if($LASTEXITCODE -ne 0){throw 'R108 synthetic Go interoperability failed'}
}finally{
 Remove-Item Env:HNL_R108_SYNTHETIC_REQUEST -ErrorAction SilentlyContinue
 Remove-Item -LiteralPath $tmp -Force
}
Write-Host 'FIXTURE PASS test_modern_request_r108_windows.ps1'
