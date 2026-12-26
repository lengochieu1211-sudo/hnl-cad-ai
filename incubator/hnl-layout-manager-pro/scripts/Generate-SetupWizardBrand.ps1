param([Parameter(Mandatory=$true)][string]$InstallerDir)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$asset = Join-Path $InstallerDir 'assets\HNL-HCF-original.png'
$target = Join-Path $InstallerDir 'assets\HNL-Layout-Small.bmp'
# Same HCF small wizard logo: transparent master, 64x64 on white, 2 px padding,
# contained bicubic scaling, no distortion. The HCF master is hash-pinned by Installer-Icon.py.
$source=[System.Drawing.Image]::FromFile($asset)
$small=[System.Drawing.Bitmap]::new(64,64,[System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g=[System.Drawing.Graphics]::FromImage($small)
try {
  $g.Clear([System.Drawing.Color]::White)
  $g.CompositingMode=[System.Drawing.Drawing2D.CompositingMode]::SourceOver
  $g.InterpolationMode=[System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.SmoothingMode=[System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
  $g.PixelOffsetMode=[System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $scale=[Math]::Min(60/[double]$source.Width,60/[double]$source.Height)
  $w=[int][Math]::Round($source.Width*$scale)
  $h=[int][Math]::Round($source.Height*$scale)
  $g.DrawImage($source,[int][Math]::Floor((64-$w)/2.0),[int][Math]::Floor((64-$h)/2.0),$w,$h)
  $small.Save($target,[System.Drawing.Imaging.ImageFormat]::Bmp)
} finally {$g.Dispose();$small.Dispose();$source.Dispose()}
$decoded=[System.Drawing.Image]::FromFile($target)
try {if($decoded.Width -ne 64 -or $decoded.Height -ne 64){throw 'Invalid HCF wizard bitmap'}} finally{$decoded.Dispose()}
