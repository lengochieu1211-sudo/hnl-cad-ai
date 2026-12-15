param([switch]$Confirmed)
$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
if(!$Confirmed){throw 'Explicit user consent required. Run Setup-Voice.cmd.'}
[Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12
$base=Join-Path $env:LOCALAPPDATA 'HNL\CAD MCP Pro'
$dest=Join-Path $base 'Voice-R52'
if(Test-Path -LiteralPath $dest){throw 'Voice-R52 already exists. Back up or rename it before reinstalling; no overwrite.'}
$work=Join-Path $base ('voice-stage-'+[guid]::NewGuid().ToString('N'))
$pack=Join-Path $work 'pack'
New-Item -ItemType Directory -Path $pack -Force|Out-Null
function Fetch([string]$url,[string]$path,[string]$sha){
 Write-Host ('Downloading '+[IO.Path]::GetFileName($path))
 Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $path -TimeoutSec 600
 $actual=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
 if($sha -and $actual -cne $sha){throw ('SHA256 mismatch: '+[IO.Path]::GetFileName($path)+' observed '+$actual)}
 Write-Host ('SHA256 '+[IO.Path]::GetFileName($path)+' '+$actual)
}
function UnzipSafe([string]$zip,[string]$output){
 Add-Type -AssemblyName System.IO.Compression.FileSystem
 $archive=[IO.Compression.ZipFile]::OpenRead($zip)
 try{
  $prefix=[IO.Path]::GetFullPath($output).TrimEnd('\')+'\'
  $total=0L
  foreach($e in $archive.Entries){$target=[IO.Path]::GetFullPath((Join-Path $output $e.FullName));$total+=$e.Length;if(!$target.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or $e.FullName.Contains(':') -or $total -gt 500MB){throw 'Invalid zip path/size'}}
 }finally{$archive.Dispose()}
 [IO.Compression.ZipFile]::ExtractToDirectory($zip,$output)
}
function CopyEngine($zip,$name,$exe){
 $out=Join-Path $work ('extract-'+$name);UnzipSafe $zip $out
 $found=@(Get-ChildItem -LiteralPath $out -Filter $exe -Recurse -File)
 if($found.Count -ne 1){throw ('Missing or ambiguous '+$exe)}
 Copy-Item -LiteralPath $found[0].Directory.FullName -Destination (Join-Path $pack $name) -Recurse
}
try{
 $whisper=Join-Path $work 'whisper.zip';$piper=Join-Path $work 'piper.zip'
 Fetch 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.3/whisper-bin-x64.zip' $whisper 'd824b1e37599f882b396e73f1ee0bfd5d0529f700314c48311dcbd00b803321d'
 # The old Piper GitHub release does not publish an official digest. Candidate
 # pin from third-party notes independently matched the official download in CI 49519690674; fail closed on mismatch.
 Fetch 'https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip' $piper 'f3c58906402b24f3a96d92145f58acba6d86c9b5db896d207f78dc80811efcea'
 CopyEngine $whisper 'whisper' 'whisper-cli.exe'
 CopyEngine $piper 'piper' 'piper.exe'
 $models=Join-Path $pack 'models';New-Item -ItemType Directory -Path $models|Out-Null
 Fetch 'https://huggingface.co/ggerganov/whisper.cpp/resolve/fb5ed9369c26eaf08392504d8446da431e0fffb9/ggml-base.bin' (Join-Path $models 'ggml-base.bin') '60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe'
 $url='https://huggingface.co/rhasspy/piper-voices/resolve/375a0fe641dea077c2a47b4e9a056d6da521eed3/vi/vi_VN/vais1000/medium/'
 $model='vi_VN-vais1000-medium.onnx'
 Fetch ($url+$model) (Join-Path $models $model) 'ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab'
 $config=Join-Path $models ($model+'.json')
 Fetch ($url+$model+'.json') $config 'fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0'
 # Hugging Face's git blob ETag for this small JSON is pinned.
 $raw=[IO.File]::ReadAllBytes($config);$header=[Text.Encoding]::ASCII.GetBytes(('blob '+$raw.Length+[char]0))
 $sha=[Security.Cryptography.SHA1]::Create();try{$blobHash=([BitConverter]::ToString($sha.ComputeHash([byte[]]($header+$raw)))).Replace('-','').ToLowerInvariant()}finally{$sha.Dispose()}
 if($blobHash -cne 'b11c938b28c4425d9be76beeb09d68f0d67157ba'){throw 'Piper model config blob mismatch'}
 Fetch ($url+'MODEL_CARD') (Join-Path $models 'MODEL_CARD') '302db8a930ffc2b1c2181db26deaf8272116eca2b08b8f80da6375b0a994af7b'
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'VOICE_PACK.md') -Destination (Join-Path $pack 'VOICE_PACK.md')
 $lines=New-Object 'System.Collections.Generic.List[string]';$lines.Add('HNL-VOICE-R52')
 foreach($f in Get-ChildItem -LiteralPath $pack -Recurse -File -Force){if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Unexpected link'};$rel=$f.FullName.Substring($pack.Length+1);$lines.Add(((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()+[char]9+$rel))}
 [IO.File]::WriteAllLines((Join-Path $pack 'manifest.sha256'),$lines,(New-Object Text.UTF8Encoding($false)))
 if(Test-Path -LiteralPath $dest){throw 'Voice pack destination changed'}
 Move-Item -LiteralPath $pack -Destination $dest
 Write-Host 'Voice files installed and hashes checked. No microphone or inference test yet. Return to HNL settings and test.'
}finally{if(Test-Path -LiteralPath $work){Remove-Item -LiteralPath $work -Recurse -Force}}
