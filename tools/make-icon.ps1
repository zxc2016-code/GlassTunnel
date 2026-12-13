param(
    [string]$Output = ""
)

# Generate a multi-size app.ico (16/24/32/48/64/128/256) with System.Drawing.
if ([string]::IsNullOrWhiteSpace($Output)) {
    $Output = Join-Path $PSScriptRoot '..\src\GlassMonitor.App\Assets\app.ico'
}

Add-Type -AssemblyName System.Drawing

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = New-Object System.Collections.ArrayList

foreach ($size in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit
    $g.Clear([System.Drawing.Color]::Transparent)

    $inset = [Math]::Max(0.5, $size * 0.03)
    $radius = $size * 0.24
    $path = New-RoundedPath $inset $inset ($size - 2 * $inset) ($size - 2 * $inset) $radius

    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $gradient = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 24, 36, 58),
        [System.Drawing.Color]::FromArgb(255, 5, 8, 15),
        50.0)
    $g.FillPath($gradient, $path)
    $gradient.Dispose()

    $shine = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(55, 255, 255, 255),
        [System.Drawing.Color]::FromArgb(0, 255, 255, 255),
        90.0)
    $g.FillPath($shine, $path)
    $shine.Dispose()

    $glowSize = $size * 0.72
    $glowPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glowPath.AddEllipse($size * 0.52, -$size * 0.18, $glowSize, $glowSize)
    $glow = New-Object System.Drawing.Drawing2D.PathGradientBrush($glowPath)
    $glow.CenterColor = [System.Drawing.Color]::FromArgb(110, 94, 231, 255)
    $glow.SurroundColors = @([System.Drawing.Color]::FromArgb(0, 94, 231, 255))
    $g.FillPath($glow, $glowPath)
    $glow.Dispose()
    $glowPath.Dispose()

    $border = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 255, 255, 255), [Math]::Max(1, $size * 0.012))
    $g.DrawPath($border, $path)
    $border.Dispose()

    $fontSize = $size * 0.56
    $font = New-Object System.Drawing.Font('Segoe UI', $fontSize, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = [System.Drawing.StringAlignment]::Center
    $format.LineAlignment = [System.Drawing.StringAlignment]::Center
    $textBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(248, 247, 251, 255))
    $textRect = [System.Drawing.RectangleF]::new([single]0, [single](-$size * 0.02), [single]$size, [single]$size)
    $g.DrawString('G', $font, $textBrush, $textRect, $format)
    $textBrush.Dispose()
    $format.Dispose()
    $font.Dispose()

    $dot = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(230, 167, 139, 250))
    $dotSize = [Math]::Max(2, $size * 0.10)
    $g.FillEllipse($dot, $size * 0.70, $size * 0.70, $dotSize, $dotSize)
    $dot.Dispose()

    $g.Dispose()
    $path.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    [void]$images.Add($ms.ToArray())
    $ms.Dispose()
}

$dir = Split-Path -Parent $Output
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }

$stream = [System.IO.File]::Create($Output)
$writer = New-Object System.IO.BinaryWriter($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $bytes = $images[$i]
    $writer.Write([Byte]$(if ($size -ge 256) { 0 } else { $size }))
    $writer.Write([Byte]$(if ($size -ge 256) { 0 } else { $size }))
    $writer.Write([Byte]0)
    $writer.Write([Byte]0)
    $writer.Write([UInt16]1)
    $writer.Write([UInt16]32)
    $writer.Write([UInt32]$bytes.Length)
    $writer.Write([UInt32]$offset)
    $offset += $bytes.Length
}

foreach ($bytes in $images) {
    $writer.Write($bytes)
}

$writer.Flush()
$writer.Close()
$stream.Close()

Write-Host "ICO written: $Output ($((Get-Item $Output).Length) bytes)"
