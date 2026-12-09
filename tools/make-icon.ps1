param([string]$Out, [string]$PreviewPng)
Add-Type -AssemblyName System.Drawing

function RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

function Render([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    $accent = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 88, 101, 242))
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $flame = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 254, 231, 92))

    $g.FillPath($accent, (RoundRect 0 0 ($size) ($size) (56 * $s)))
    $f = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cx = 128 * $s
    $f.AddBezier(($cx), (40 * $s), ($cx + 34 * $s), (78 * $s), ($cx + 30 * $s), (104 * $s), ($cx), (106 * $s))
    $f.AddBezier(($cx), (106 * $s), ($cx - 30 * $s), (104 * $s), ($cx - 34 * $s), (78 * $s), ($cx), (40 * $s))
    $f.CloseFigure()
    $g.FillPath($flame, $f)
    $g.FillPath($white, (RoundRect (44 * $s) (114 * $s) (168 * $s) (30 * $s) (8 * $s)))
    $g.FillRectangle($white, (86 * $s), (140 * $s), (84 * $s), (56 * $s))
    $g.FillPath($white, (RoundRect (62 * $s) (192 * $s) (132 * $s) (28 * $s) (8 * $s)))
    $g.Dispose()
    $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngs = foreach ($sz in $sizes) {
    $b = Render $sz; $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose(); , $ms.ToArray()
}
$fs = [System.IO.File]::Create($Out); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $dim = if ($sz -ge 256) { 0 } else { $sz }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
if ($PreviewPng) { $b = Render 256; $b.Save($PreviewPng); $b.Dispose() }
"wrote $Out"
