$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$assetsDir = Join-Path $repoRoot "src\QuotaPulse.App\Assets"
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null
$icoPath = Join-Path $assetsDir "QuotaPulse.ico"

function New-QuotaPulseBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = [float]$size
    $pad = $s * 0.05
    $w = $s - ($pad * 2)
    $rad = $s * 0.24

    # Fondo squircle oscuro con gradiente sutil
    $bgPath = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $rad * 2
    $bgPath.AddArc($pad, $pad, $d, $d, 180, 90)
    $bgPath.AddArc($pad + $w - $d, $pad, $d, $d, 270, 90)
    $bgPath.AddArc($pad + $w - $d, $pad + $w - $d, $d, $d, 0, 90)
    $bgPath.AddArc($pad, $pad + $w - $d, $d, $d, 90, 90)
    $bgPath.CloseFigure()

    $rect = New-Object System.Drawing.RectangleF($pad, $pad, $w, $w)
    $bgBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        $rect,
        [System.Drawing.Color]::FromArgb(255, 18, 28, 50),
        [System.Drawing.Color]::FromArgb(255, 9, 14, 28),
        45.0)
    $g.FillPath($bgBrush, $bgPath)

    $borderPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(180, 56, 75, 108), [Math]::Max(1.0, $s * 0.032))
    $g.DrawPath($borderPen, $bgPath)

    # Anillo tri-proveedor (Gemini Esmeralda #10B981 + Claude Violeta #A855F7 + Codex Cyan #38BDF8)
    $ringPad = $s * 0.17
    $ringSize = $s - ($ringPad * 2)
    $ringRect = New-Object System.Drawing.RectangleF($ringPad, $ringPad, $ringSize, $ringSize)
    $ringThick = [Math]::Max(1.8, $s * 0.085)

    $trackPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(65, 148, 163, 184), $ringThick)
    $g.DrawEllipse($trackPen, $ringRect)

    $gemPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 16, 185, 129), $ringThick)
    $gemPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $gemPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($gemPen, $ringRect, -135, 105)

    $codexPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 56, 189, 248), $ringThick)
    $codexPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $codexPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($codexPen, $ringRect, -15, 105)

    $claudePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 168, 85, 247), $ringThick)
    $claudePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $claudePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($claudePen, $ringRect, 105, 105)

    # Pulso ECG luminoso central
    $pulsePoints = @(
        (New-Object System.Drawing.PointF(($s * 0.24), ($s * 0.52))),
        (New-Object System.Drawing.PointF(($s * 0.37), ($s * 0.52))),
        (New-Object System.Drawing.PointF(($s * 0.44), ($s * 0.33))),
        (New-Object System.Drawing.PointF(($s * 0.53), ($s * 0.68))),
        (New-Object System.Drawing.PointF(($s * 0.61), ($s * 0.46))),
        (New-Object System.Drawing.PointF(($s * 0.67), ($s * 0.52))),
        (New-Object System.Drawing.PointF(($s * 0.76), ($s * 0.52)))
    )
    $glowPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(95, 56, 189, 248), [Math]::Max(2.2, $s * 0.11))
    $glowPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $glowPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $glowPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLines($glowPen, $pulsePoints)

    $pulsePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 240, 249, 255), [Math]::Max(1.3, $s * 0.055))
    $pulsePen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $pulsePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pulsePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLines($pulsePen, $pulsePoints)

    $glowPen.Dispose()
    $pulsePen.Dispose()
    $gemPen.Dispose()
    $codexPen.Dispose()
    $claudePen.Dispose()
    $trackPen.Dispose()
    $borderPen.Dispose()
    $bgBrush.Dispose()
    $bgPath.Dispose()
    $g.Dispose()
    return $bmp
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$pngFrames = New-Object System.Collections.Generic.List[byte[]]

foreach ($sz in $sizes) {
    $bmp = New-QuotaPulseBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngFrames.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}

# Escribir contenedor ICO multi-resolución (PNG-in-ICO estándar Windows)
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $dimByte = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
    $frame = $pngFrames[$i]
    $bw.Write($dimByte)
    $bw.Write($dimByte)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$frame.Length)
    $bw.Write([UInt32]$offset)
    $offset += $frame.Length
}
foreach ($frame in $pngFrames) {
    $bw.Write($frame)
}
$bw.Dispose()
$fs.Dispose()

$loaded = New-Object System.Drawing.Icon($icoPath)
Write-Host "Icono multi-resolución creado y verificado: $icoPath ($($loaded.Width)x$($loaded.Height), $((Get-Item $icoPath).Length) bytes)"
$loaded.Dispose()
