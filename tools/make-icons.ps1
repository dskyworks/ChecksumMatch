param(
    [Parameter(Mandatory = $true)][string]$AppIconPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-RoundedRectPath {
    param([single]$X, [single]$Y, [single]$W, [single]$H, [single]$R)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $R * 2
    $path.AddArc($X, $Y, $d, $d, 180, 90)
    $path.AddArc($X + $W - $d, $Y, $d, $d, 270, 90)
    $path.AddArc($X + $W - $d, $Y + $H - $d, $d, $d, 0, 90)
    $path.AddArc($X, $Y + $H - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function New-LogoPngBytes {
    param([int]$Size)

    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $Size / 256.0
    $inset = 12.0 * $s
    $radius = 58.0 * $s
    $rect = New-Object System.Drawing.RectangleF($inset, $inset, ($Size - 2 * $inset), ($Size - 2 * $inset))
    $shape = New-RoundedRectPath $rect.X $rect.Y $rect.Width $rect.Height $radius

    $c1 = [System.Drawing.ColorTranslator]::FromHtml('#22D3EE')
    $c2 = [System.Drawing.ColorTranslator]::FromHtml('#0EA5E9')
    $c3 = [System.Drawing.ColorTranslator]::FromHtml('#2563EB')

    $p1 = New-Object System.Drawing.PointF(0, 0)
    $p2 = New-Object System.Drawing.PointF($Size, $Size)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush($p1, $p2, $c1, $c3)
    $blend = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $blend.Colors = @($c1, $c2, $c3)
    $blend.Positions = @(0.0, 0.5, 1.0)
    $gradient.InterpolationColors = $blend
    $g.FillPath($gradient, $shape)

    # Soft top highlight for depth.
    $highlightRect = New-Object System.Drawing.RectangleF($rect.X, $rect.Y, $rect.Width, ($rect.Height * 0.52))
    $highlightPath = New-RoundedRectPath $highlightRect.X $highlightRect.Y $highlightRect.Width ($highlightRect.Height + $radius) $radius
    $h1 = [System.Drawing.Color]::FromArgb(36, 255, 255, 255)
    $h2 = [System.Drawing.Color]::FromArgb(0, 255, 255, 255)
    $hp1 = New-Object System.Drawing.PointF(0, $highlightRect.Y)
    $hp2 = New-Object System.Drawing.PointF(0, $highlightRect.Bottom)
    $highlightBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($hp1, $hp2, $h1, $h2)
    $g.SetClip($shape)
    $g.FillPath($highlightBrush, $highlightPath)
    $g.ResetClip()

    # Clean, balanced check mark with rounded ends.
    [System.Drawing.PointF[]]$checkPoints = @(
        (New-Object System.Drawing.PointF((71.0 * $s), (131.0 * $s))),
        (New-Object System.Drawing.PointF((109.0 * $s), (169.0 * $s))),
        (New-Object System.Drawing.PointF((185.0 * $s), (83.0 * $s)))
    )
    [System.Drawing.PointF[]]$shadowPoints = @(
        (New-Object System.Drawing.PointF((71.0 * $s), (136.0 * $s))),
        (New-Object System.Drawing.PointF((109.0 * $s), (174.0 * $s))),
        (New-Object System.Drawing.PointF((185.0 * $s), (88.0 * $s)))
    )
    $shadowPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(45, 12, 46, 120), [single](26.0 * $s))
    $shadowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $shadowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $shadowPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($shadowPen, $shadowPoints)

    $checkPen = New-Object System.Drawing.Pen([System.Drawing.Color]::White, [single](26.0 * $s))
    $checkPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $checkPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $g.DrawLines($checkPen, $checkPoints)

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $ms.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    $shape.Dispose()
    $gradient.Dispose()
    $highlightBrush.Dispose()
    $highlightPath.Dispose()
    $shadowPen.Dispose()
    $checkPen.Dispose()
    return $bytes
}

function Write-BytesFile {
    param([string]$Path, [byte[]]$Bytes)
    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    [System.IO.File]::WriteAllBytes($Path, $Bytes)
}

function Write-IcoFile {
    param([string]$Path)

    $sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
    $images = @()
    foreach ($size in $sizes) {
        $images += , @($size, (New-LogoPngBytes -Size $size))
    }

    $dir = Split-Path -Parent $Path
    if ($dir -and -not (Test-Path -LiteralPath $dir)) {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }

    $fs = [System.IO.File]::Create($Path)
    $bw = New-Object System.IO.BinaryWriter($fs)
    $bw.Write([UInt16]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]$images.Count)

    $offset = 6 + (16 * $images.Count)
    foreach ($img in $images) {
        $size = [int]$img[0]
        $bytes = [byte[]]$img[1]
        $dim = if ($size -ge 256) { 0 } else { $size }
        $bw.Write([byte]$dim)
        $bw.Write([byte]$dim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([UInt16]1)
        $bw.Write([UInt16]32)
        $bw.Write([UInt32]$bytes.Length)
        $bw.Write([UInt32]$offset)
        $offset += $bytes.Length
    }
    foreach ($img in $images) {
        $bw.Write([byte[]]$img[1])
    }
    $bw.Flush()
    $bw.Dispose()
    $fs.Dispose()
}

# App logo and icon derived from the same artwork.
$appLogoPath = Join-Path (Split-Path -Parent $AppIconPath) 'logo.png'
$logoPng = New-LogoPngBytes -Size 256
Write-BytesFile -Path $appLogoPath -Bytes $logoPng
Write-IcoFile -Path $AppIconPath

Write-Host "Icons written: $AppIconPath, $appLogoPath"
