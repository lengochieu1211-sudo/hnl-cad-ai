param([Parameter(Mandatory=$true)][string]$Root)
$ErrorActionPreference='Stop'
$lines = foreach($name in @('Cad.cs','Core.cs','HnlLayout.csproj','LegacyCommands.cs','Panel.cs','SplitDrawing.cs')) {
    $hash=(Get-FileHash -LiteralPath (Join-Path $Root "src\$name") -Algorithm SHA256).Hash.ToLowerInvariant()
    "$name=$hash`n"
}
$alg=[Security.Cryptography.SHA256]::Create()
try { $bytes=$alg.ComputeHash([Text.Encoding]::ASCII.GetBytes(($lines -join ''))); [BitConverter]::ToString($bytes).Replace('-','').ToLowerInvariant() } finally {$alg.Dispose()}
