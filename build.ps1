$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir = Join-Path $root 'src'
$outExe = Join-Path $root 'CarltonPet.exe'
$icoPath = Join-Path $root 'carlton.ico'

$fwDir = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fwDir 'csc.exe'
$wpfDir = Join-Path $fwDir 'WPF'

if (-not (Test-Path $csc)) {
    throw "未找到 .NET Framework 编译器: $csc"
}

# 1. Generate authentic white stitched ghost-sheet Carlton .ico using System.Drawing
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 64, 64
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)

$white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(248, 250, 252))
$shade = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(204, 216, 222))
$dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(46, 48, 60))
$outline = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(64, 70, 78), 3.0)
$outline.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
$stitch = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(124, 134, 142), 2.0)

# Dark pointed little feet peeking beneath
$g.FillPolygon($dark, [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF 18, 49),
    (New-Object System.Drawing.PointF 23, 60),
    (New-Object System.Drawing.PointF 29, 49)
))
$g.FillPolygon($dark, [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF 35, 49),
    (New-Object System.Drawing.PointF 41, 60),
    (New-Object System.Drawing.PointF 46, 49)
))

# Flowing ghost-sheet silhouette with upright pointy ears
$pts = [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF 7, 46),
    (New-Object System.Drawing.PointF 15, 22),
    (New-Object System.Drawing.PointF 22, 6),
    (New-Object System.Drawing.PointF 29, 17),
    (New-Object System.Drawing.PointF 35, 17),
    (New-Object System.Drawing.PointF 42, 6),
    (New-Object System.Drawing.PointF 49, 22),
    (New-Object System.Drawing.PointF 57, 46),
    (New-Object System.Drawing.PointF 44, 52),
    (New-Object System.Drawing.PointF 32, 49),
    (New-Object System.Drawing.PointF 20, 52)
)
$g.FillPolygon($white, $pts)
$g.FillPolygon($shade, [System.Drawing.PointF[]]@(
    (New-Object System.Drawing.PointF 40, 26),
    (New-Object System.Drawing.PointF 55, 46),
    (New-Object System.Drawing.PointF 44, 51),
    (New-Object System.Drawing.PointF 34, 49)
))
$g.DrawPolygon($outline, $pts)

# Ear stitch & diagonal skirt stitch
$g.DrawLine($stitch, 17, 16, 28, 19)
$g.DrawLine($stitch, 46, 26, 22, 50)
$g.DrawLine($stitch, 38, 30, 42, 34)
$g.DrawLine($stitch, 32, 36, 36, 40)
$g.DrawLine($stitch, 26, 42, 30, 46)

# Minimal 0 . 0 eyes & snout dot
$g.FillEllipse($dark, 23, 27, 5, 7)
$g.FillEllipse($dark, 36, 27, 5, 7)
$g.FillEllipse($dark, 30.5, 32.5, 3.4, 2.6)

$g.Dispose()

# Save as PNG-in-ICO
$pngStream = New-Object System.IO.MemoryStream
$bmp.Save($pngStream, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $pngStream.ToArray()
$pngStream.Dispose()
$bmp.Dispose()

$fs = [System.IO.File]::Open($icoPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]1)
$bw.Write([Byte]64)
$bw.Write([Byte]64)
$bw.Write([Byte]0)
$bw.Write([Byte]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]32)
$bw.Write([UInt32]$pngBytes.Length)
$bw.Write([UInt32]22)
$bw.Write($pngBytes)
$bw.Close()
$fs.Close()

# 2. Compile WPF WinExe using csc.exe
$sources = Get-ChildItem -Path $srcDir -Filter '*.cs' | ForEach-Object { $_.FullName }

$argsList = @(
    '/nologo',
    '/target:winexe',
    '/optimize+',
    '/utf8output',
    "/out:$outExe",
    "/win32icon:$icoPath",
    "/reference:$wpfDir\PresentationFramework.dll",
    "/reference:$wpfDir\PresentationCore.dll",
    "/reference:$wpfDir\WindowsBase.dll",
    "/reference:$fwDir\System.Xaml.dll",
    "/reference:$fwDir\System.Windows.Forms.dll",
    "/reference:$fwDir\System.Drawing.dll"
) + $sources

Write-Host "正在编译 CarltonPet.exe ..."
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "编译失败，退出码: $LASTEXITCODE"
}

Write-Host "编译成功: $outExe"
