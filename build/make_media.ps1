param([string]$OutDir)
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Get-Col([string]$hex, [int]$a = 255) {
    $h = $hex.TrimStart('#')
    [System.Drawing.Color]::FromArgb($a, [Convert]::ToInt32($h.Substring(0,2),16), [Convert]::ToInt32($h.Substring(2,2),16), [Convert]::ToInt32($h.Substring(4,2),16))
}
function New-Canvas([int]$w, [int]$h) {
    $bmp = New-Object System.Drawing.Bitmap $w, $h
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.InterpolationMode = 'HighQualityBicubic'
    $rect = New-Object System.Drawing.Rectangle 0, 0, $w, $h
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, (Get-Col '17222F'), (Get-Col '0B1118'), 90.0
    $g.FillRectangle($br, $rect)
    # faint grid, like a waveform editor
    $pen = New-Object System.Drawing.Pen (Get-Col 'FFFFFF' 10), 1
    for ($x = 0; $x -lt $w; $x += 60) { $g.DrawLine($pen, $x, 0, $x, $h) }
    for ($y = 0; $y -lt $h; $y += 60) { $g.DrawLine($pen, 0, $y, $w, $y) }
    return @($bmp, $g)
}
function Write-Text($g, [string]$text, [string]$font, [float]$size, [string]$style, $color, [float]$x, [float]$y) {
    $f = New-Object System.Drawing.Font $font, $size, ([System.Drawing.FontStyle]$style), ([System.Drawing.GraphicsUnit]::Pixel)
    $b = New-Object System.Drawing.SolidBrush $color
    $g.DrawString($text, $f, $b, $x, $y)
    $f.Dispose(); $b.Dispose()
}
# Rail seen from the side: sleepers, rail head, joint gaps every $rail px starting at $offset.
function Draw-Track($g, [float]$x0, [float]$x1, [float]$y, [float]$rail, [float]$offset, [float]$scale = 1) {
    $sleeper = New-Object System.Drawing.SolidBrush (Get-Col '4A3B2E')
    $ballast = New-Object System.Drawing.SolidBrush (Get-Col '2A2F35')
    $g.FillRectangle($ballast, $x0, $y + 14*$scale, $x1 - $x0, 26*$scale)
    for ($x = $x0; $x -lt $x1; $x += 34*$scale) { $g.FillRectangle($sleeper, $x, $y + 10*$scale, 20*$scale, 12*$scale) }
    $railBr = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF $x0, $y, ($x1-$x0), (12*$scale)), (Get-Col 'D5DEE7'), (Get-Col '6F7B87'), 90.0
    $g.FillRectangle($railBr, $x0, $y, $x1 - $x0, 11*$scale)
    $gap = New-Object System.Drawing.SolidBrush (Get-Col '0B1118')
    $plate = New-Object System.Drawing.SolidBrush (Get-Col '8A949E')
    $joints = @()
    for ($x = $x0 + $offset; $x -lt $x1; $x += $rail) {
        $g.FillRectangle($plate, $x - 16*$scale, $y + 4*$scale, 32*$scale, 6*$scale)
        $g.FillRectangle($gap, $x - 1.5*$scale, $y - 1, 3*$scale, 12*$scale)
        $joints += $x
    }
    return ,$joints
}
# Decaying clack burst starting at $x, drawn into a points list (audio-like waveform).
function Get-Wave([float]$x0, [float]$x1, [float]$base, $bursts, [float]$seed) {
    $pts = New-Object System.Collections.Generic.List[System.Drawing.PointF]
    $rnd = New-Object System.Random ([int]$seed)
    for ($x = $x0; $x -le $x1; $x += 1.5) {
        $v = ($rnd.NextDouble() - 0.5) * 3.0
        foreach ($b in $bursts) {
            $d = $x - $b[0]
            if ($d -ge 0 -and $d -lt 260) { $v += $b[1] * [Math]::Exp(-$d / 38.0) * [Math]::Sin($d / 3.1) * (0.8 + 0.4*$rnd.NextDouble()) }
        }
        $pts.Add((New-Object System.Drawing.PointF $x, ($base + $v)))
    }
    return ,$pts.ToArray()
}
function Draw-Car($g, [float]$cx, [float]$railY, [float]$len, [float]$scale, $axlesRel) {
    $bodyH = 130*$scale
    $bx = $cx - $len/2; $by = $railY - 52*$scale - $bodyH
    $body = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.RectangleF $bx, $by, $len, $bodyH), (Get-Col '7A3B2A'), (Get-Col '4C2318'), 90.0
    $g.FillRectangle($body, $bx, $by, $len, $bodyH)
    $rib = New-Object System.Drawing.Pen (Get-Col '000000' 60), (3*$scale)
    for ($x = $bx + 30*$scale; $x -lt $bx + $len - 10; $x += 42*$scale) { $g.DrawLine($rib, $x, $by + 6*$scale, $x, $by + $bodyH - 6*$scale) }
    $door = New-Object System.Drawing.Pen (Get-Col 'C9A27A' 160), (3*$scale)
    $g.DrawRectangle($door, $cx - 50*$scale, $by + 14*$scale, 100*$scale, $bodyH - 28*$scale)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '2B2F33')), $bx - 10*$scale, $by + $bodyH, $len + 20*$scale, 12*$scale)
    $wheelBr = New-Object System.Drawing.SolidBrush (Get-Col '1E2226')
    $rim = New-Object System.Drawing.Pen (Get-Col '9AA5AF'), (3*$scale)
    $r = 21*$scale
    $centres = @()
    foreach ($a in $axlesRel) {
        $wx = $bx + $a*$len
        $g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '30363C')), $wx - 8*$scale, $railY - 52*$scale, 16*$scale, 14*$scale)
        $g.FillEllipse($wheelBr, $wx - $r, $railY - 2*$r, 2*$r, 2*$r)
        $g.DrawEllipse($rim, $wx - $r, $railY - 2*$r, 2*$r, 2*$r)
        $g.FillEllipse((New-Object System.Drawing.SolidBrush (Get-Col '9AA5AF')), $wx - 4*$scale, $railY - $r - 4*$scale, 8*$scale, 8*$scale)
        $centres += $wx
    }
    return ,$centres
}
function Save-Png($bmp, $g, [string]$path) { $g.Dispose(); $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose() }

$amber = Get-Col 'F2A33A'; $teal = Get-Col '3FC1C9'; $white = Get-Col 'F4F7FA'; $muted = Get-Col 'A9B6C3'

# ---------------- Header 1920x480 ----------------
$c = New-Canvas 1920 480; $bmp = $c[0]; $g = $c[1]
$railY = 400
$joints = Draw-Track $g 0 1920 $railY 300 120 1.0
$bursts = @(); $i = 0
foreach ($j in $joints) { $bursts += ,@($j, (26 + 14*(($i*7919) % 5)/4.0)); $i++ }
$wave = Get-Wave 0 1920 305 $bursts 7
$g.DrawLines((New-Object System.Drawing.Pen $teal, 2.2), $wave)
$axles = Draw-Car $g 1450 $railY 560 1.0 @(0.12, 0.24, 0.76, 0.88)
foreach ($j in $joints) {
    $g.FillEllipse((New-Object System.Drawing.SolidBrush (Get-Col 'F2A33A' 70)), $j - 18, $railY - 14, 36, 36)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $amber), $j - 6, $railY - 2, 12, 12)
}
Write-Text $g 'Dynamic Track & Brake Acoustics' 'Segoe UI' 76 'Bold' $white 70 48
Write-Text $g 'Per-axle rail joints  ·  switches  ·  low-speed brakes' 'Segoe UI' 34 'Regular' $muted 76 150
Write-Text $g 'v0.1  ·  RAILROADER SOUND MOD' 'Segoe UI' 22 'Bold' $amber 78 205
Save-Png $bmp $g (Join-Path $OutDir 'header_1920x480.png')

# ---------------- Image 1: every axle, every joint ----------------
$c = New-Canvas 1920 1080; $bmp = $c[0]; $g = $c[1]
Write-Text $g 'Every axle. Every joint.' 'Segoe UI' 84 'Bold' $white 90 70
Write-Text $g 'Real car geometry, rail length from the track class, a fixed character for every joint.' 'Segoe UI' 34 'Regular' $muted 96 180
$railY = 600
$joints = Draw-Track $g 0 1920 $railY 520 226 1.6
$axles = Draw-Car $g 980 $railY 820 1.6 @(0.10, 0.215, 0.785, 0.90)
# impact flashes where wheels meet joints
foreach ($j in $joints) {
    $g.FillEllipse((New-Object System.Drawing.SolidBrush (Get-Col 'F2A33A' 60)), $j - 30, $railY - 22, 60, 60)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $amber), $j - 9, $railY - 2, 18, 18)
}
# waveform: ta-dum ... ta-dum (truck pairs), quieter as speed rises
$wb = @(); $t = 0
foreach ($p in @(150, 245, 720, 815, 1290, 1385)) { $wb += ,@($p, (52 - 4*$t)); $t++ }
$wave = Get-Wave 90 1830 850 $wb 11
$g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '000000' 70)), 80, 760, 1760, 180)
$g.DrawLines((New-Object System.Drawing.Pen $teal, 2.6), $wave)
Write-Text $g 'ta-dum' 'Segoe UI' 30 'Italic' $amber 150 772
Write-Text $g 'ta-dum' 'Segoe UI' 30 'Italic' $amber 720 772
Write-Text $g 'ta-dum' 'Segoe UI' 30 'Italic' $amber 1290 772
# class legend
Write-Text $g 'Rail length per class' 'Segoe UI' 28 'Bold' $white 90 965
$lens = @(12.5, 15, 18, 25, 30); $x = 430
for ($k = 0; $k -lt 5; $k++) {
    $wbar = $lens[$k] * 9
    $g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '9AA7B4')), $x, 978, $wbar, 14)
    Write-Text $g ("C{0}  {1} m" -f ($k+1), $lens[$k]) 'Segoe UI' 22 'Regular' $muted $x 998
    $x += $wbar + 40
}
Save-Png $bmp $g (Join-Path $OutDir 'image1_every_axle.png')

# ---------------- Image 2: brakes + tuning ----------------
$c = New-Canvas 1920 1080; $bmp = $c[0]; $g = $c[1]
Write-Text $g 'Brakes that fade like the real thing' 'Segoe UI' 78 'Bold' $white 90 70
Write-Text $g 'Four speed bands, fade-in 3 mph above, fade-out over the last metre. Tune it all live: Ctrl+Shift+A.' 'Segoe UI' 32 'Regular' $muted 96 175
# chart area
$cx0 = 140; $cx1 = 1780; $cy0 = 300; $cy1 = 860
$axis = New-Object System.Drawing.Pen (Get-Col 'A9B6C3' 160), 2
$g.DrawLine($axis, $cx0, $cy1, $cx1, $cy1); $g.DrawLine($axis, $cx0, $cy0, $cx0, $cy1)
function Get-X([float]$kmh) { return $script:cx0 + (20.0 - $kmh) / 20.0 * ($script:cx1 - $script:cx0) }
function Get-Y([float]$v) { return $script:cy1 - $v * ($script:cy1 - $script:cy0 - 40) }
$bands = @(
    @{ n = '15-10 km/h'; c = '3FC1C9'; p = @(15.5, 14.5, 10.5, 9.5) },
    @{ n = '10-6'; c = '6FA8FF'; p = @(10.5, 9.5, 6.5, 5.5) },
    @{ n = '6-3'; c = 'B48CFF'; p = @(6.5, 5.5, 3.3, 2.7) },
    @{ n = '3-stop (screech end)'; c = 'F2A33A'; p = @(3.3, 2.7, 0.0, 0.0) }
)
foreach ($b in $bands) {
    $p = $b.p
    $pts = @(
        (New-Object System.Drawing.PointF (Get-X $p[0]), (Get-Y 0)),
        (New-Object System.Drawing.PointF (Get-X $p[1]), (Get-Y 1)),
        (New-Object System.Drawing.PointF (Get-X $p[2]), (Get-Y 1)),
        (New-Object System.Drawing.PointF (Get-X $p[3]), (Get-Y 0)))
    if ($b.n -like '15-10*') {
        # fade-in ramp from 3 mph (4.8 km/h) above the band
        $pts[0] = New-Object System.Drawing.PointF (Get-X ($p[0] + 4.8)), (Get-Y 0)
    }
    if ($b.n -like '3-stop*') {
        # fade-out over the last metre
        $pts = @($pts[0], $pts[1], (New-Object System.Drawing.PointF (Get-X 0.9), (Get-Y 1)), (New-Object System.Drawing.PointF (Get-X 0), (Get-Y 0)))
    }
    $pa = [System.Drawing.PointF[]]$pts; $g.FillPolygon((New-Object System.Drawing.SolidBrush (Get-Col $b.c 70)), $pa)
    $g.DrawPolygon((New-Object System.Drawing.Pen (Get-Col $b.c), 3), $pa)
    Write-Text $g $b.n 'Segoe UI' 26 'Bold' (Get-Col $b.c) ((Get-X (($p[1] + $p[2]) / 2)) - 70) ((Get-Y 1) - 44)
}
foreach ($k in @(20, 15, 10, 6, 3, 0)) {
    $x = Get-X $k
    $g.DrawLine((New-Object System.Drawing.Pen (Get-Col 'A9B6C3' 60), 1), $x, $cy0, $x, $cy1)
    Write-Text $g ("$k") 'Segoe UI' 24 'Regular' $muted ($x - 10) ($cy1 + 10)
}
Write-Text $g 'speed, km/h  →  stop' 'Segoe UI' 24 'Italic' $muted ($cx1 - 250) ($cy1 + 44)
Write-Text $g 'fade-in' 'Segoe UI' 24 'Italic' $teal ((Get-X 18.6) - 30) ((Get-Y 0.45))
Write-Text $g 'last metre' 'Segoe UI' 24 'Italic' $amber ((Get-X 0.5) - 120) ((Get-Y 0.45))
# mini tuning-window mock
$wx = 140; $wy = 935; $ww = 520; $wh = 120
$g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '0B1118' 230)), $wx, $wy, $ww, $wh)
$g.DrawRectangle((New-Object System.Drawing.Pen (Get-Col 'A9B6C3' 120), 2), $wx, $wy, $ww, $wh)
Write-Text $g 'Ctrl+Shift+A  ·  live tuning' 'Segoe UI' 22 'Bold' $white ($wx + 16) ($wy + 10)
$labels = @('Fade out over the last', 'Fade in over'); $vals = @(0.35, 0.55)
for ($k = 0; $k -lt 2; $k++) {
    $ly = $wy + 52 + $k*32
    Write-Text $g $labels[$k] 'Segoe UI' 18 'Regular' $muted ($wx + 16) ($ly - 6)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush (Get-Col '3A4653')), ($wx + 250), ($ly + 4), 240, 4)
    $g.FillEllipse((New-Object System.Drawing.SolidBrush $amber), ($wx + 250 + 240*$vals[$k] - 8), ($ly - 2), 16, 16)
}
Save-Png $bmp $g (Join-Path $OutDir 'image2_brakes.png')
"done"
