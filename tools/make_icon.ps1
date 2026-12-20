# Genera el logo de GlucoWin: app.ico (16-256 px) y logo.png (1024 px)
# Diseño: cuadrado redondeado oscuro (pizarra) con la banda verde del rango objetivo y una línea de glucosa
# que dibuja una "W" (de GlucoWin) en degradado verde -> cian, terminada en un punto: la lectura actual.
# Sin gota de sangre (símbolo muy usado por otras apps de diabetes) ni cuadrados de colores (logo de Microsoft).
param([string]$outDir = (Join-Path $PSScriptRoot '..'))
Add-Type -AssemblyName System.Drawing

function Rnd([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); return $p
}

function Render([int]$S, [bool]$detail) {
    $bmp = New-Object Drawing.Bitmap $S, $S, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.Clear([Drawing.Color]::Transparent)
    $k = $S / 1024.0
    $m = $(if ($detail) { 40 } else { 16 }) * $k

    # background: dark slate, lighter at the top
    $bg = Rnd $m $m ($S - 2 * $m) ($S - 2 * $m) ($(if ($detail) { 220 } else { 200 }) * $k)
    $bgBrush = New-Object Drawing.Drawing2D.LinearGradientBrush ([Drawing.RectangleF]::new(0, 0, $S, $S)),
        ([Drawing.Color]::FromArgb(255, 36, 48, 68)), ([Drawing.Color]::FromArgb(255, 12, 18, 32)), 90.0
    $g.FillPath($bgBrush, $bg)
    $g.SetClip($bg)

    # the W: a glucose trace, down-up-down-up, ending in the current reading
    if ($detail) { $pts = @(@(196, 330), @(352, 700), @(512, 452), @(672, 700), @(800, 400)) }
    else { $pts = @(@(150, 280), @(330, 760), @(512, 470), @(694, 760), @(850, 330)) }
    $pf = foreach ($p in $pts) { [Drawing.PointF]::new($p[0] * $k, $p[1] * $k) }
    $last = $pf[$pf.Count - 1]

    if ($detail) {
        # target band, like the green band on GlucoWin's History chart
        $band = Rnd (120 * $k) (470 * $k) (784 * $k) (250 * $k) (36 * $k)
        $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(56, 34, 197, 94))), $band)
        $bandPen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(90, 34, 197, 94)), ([Math]::Max(1, 6 * $k))
        $bandPen.DashStyle = 'Dash'
        $g.DrawLine($bandPen, (120 * $k), (470 * $k), (904 * $k), (470 * $k))
        $g.DrawLine($bandPen, (120 * $k), (720 * $k), (904 * $k), (720 * $k))
    }

    $lineBrush = New-Object Drawing.Drawing2D.LinearGradientBrush ([Drawing.RectangleF]::new(0, 0, $S, $S)),
        ([Drawing.Color]::FromArgb(255, 34, 197, 94)), ([Drawing.Color]::FromArgb(255, 6, 182, 212)), 0.0
    $w = $(if ($detail) { 84 } else { 130 }) * $k
    if ($detail) {
        # soft glow under the line
        for ($i = 4; $i -ge 1; $i--) {
            $glow = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(14, 45, 212, 191)), ($w + $i * 26 * $k)
            $glow.LineJoin = 'Round'; $glow.StartCap = 'Round'; $glow.EndCap = 'Round'
            $g.DrawLines($glow, $pf)
        }
    }
    $pen = New-Object Drawing.Pen $lineBrush, ([Math]::Max(1.6, $w))
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'; $pen.LineJoin = 'Round'
    $g.DrawLines($pen, $pf)

    # the current reading: white dot with a cyan ring
    $r = $(if ($detail) { 92 } else { 120 }) * $k
    if ($detail) {
        for ($i = 5; $i -ge 1; $i--) {
            $gr = $r + $i * 20 * $k
            $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(16, 6, 182, 212))), ($last.X - $gr), ($last.Y - $gr), (2 * $gr), (2 * $gr))
        }
    }
    $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 6, 182, 212))), ($last.X - $r), ($last.Y - $r), (2 * $r), (2 * $r))
    $ri = $r * 0.58
    $g.FillEllipse((New-Object Drawing.SolidBrush ([Drawing.Color]::White)), ($last.X - $ri), ($last.Y - $ri), (2 * $ri), (2 * $ri))

    $g.ResetClip()
    if ($detail) {
        # thin light edge so the tile stands out on dark backgrounds
        $edge = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(40, 255, 255, 255)), ([Math]::Max(1, 6 * $k))
        $g.DrawPath($edge, $bg)
    }
    $g.Dispose()
    return $bmp
}

$big = Render 1024 $true
$big.Save((Join-Path $outDir 'logo.png'), [Drawing.Imaging.ImageFormat]::Png)

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) {
    $b = Render $s ($s -ge 40)
    $ms = New-Object IO.MemoryStream; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); ,($ms.ToArray())
}
$fs = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $w.Write([byte]($(if ($s -ge 256) {0} else {$s}))); $w.Write([byte]($(if ($s -ge 256) {0} else {$s})))
    $w.Write([byte]0); $w.Write([byte]0); $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$len); $w.Write([UInt32]$offset); $offset += $len
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush(); [IO.File]::WriteAllBytes((Join-Path $outDir 'app.ico'), $fs.ToArray())
Write-Host "Logo creado: app.ico y logo.png"
