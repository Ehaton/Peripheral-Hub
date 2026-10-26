# Generates the app icon: a blue-violet rounded tile with a white keyboard, drawn separately at each
# size so small icons stay crisp, packed into a multi-resolution .ico (PNG-compressed entries).
# Usage: powershell -File tools\make-icon.ps1
param([string]$OutDir = (Join-Path $PSScriptRoot '..\src\PeripheralHub.App\Assets'))

Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force $OutDir | Out-Null

function RoundedRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min($r * 2, [Math]::Min($w, $h))
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Render([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0

    # Tile: diagonal blue -> violet gradient, Windows 11 style rounded square.
    $inset = [Math]::Max(0.5, 8 * $s)
    $tile = RoundedRect $inset $inset ($size - 2 * $inset) ($size - 2 * $inset) (56 * $s)
    $top = [System.Drawing.Color]::FromArgb(255, 72, 132, 255)
    $bottom = [System.Drawing.Color]::FromArgb(255, 124, 77, 255)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF $size, $size), $top, $bottom
    $g.FillPath($grad, $tile)

    # Soft highlight on the upper half for depth (skipped at tiny sizes where it just muddies).
    if ($size -ge 48) {
        $hl = RoundedRect $inset $inset ($size - 2 * $inset) (($size - 2 * $inset) * 0.5) (56 * $s)
        $hlBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(28, 255, 255, 255))
        $g.FillPath($hlBrush, $hl)
    }

    # Keyboard body.
    $kw = 184 * $s; $kh = 112 * $s
    $kx = ($size - $kw) / 2; $ky = ($size - $kh) / 2 + 6 * $s
    $body = RoundedRect $kx $ky $kw $kh (18 * $s)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 255, 255, 255))
    $g.FillPath($white, $body)

    # Keys as gradient-colored cut-outs. Fewer, bigger keys at small sizes so they stay readable.
    $keyBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 96, 104, 255))
    $cols = if ($size -le 24) { 3 } elseif ($size -le 48) { 4 } else { 6 }
    $pad = 16 * $s; $gap = [Math]::Max(1, 8 * $s)
    $rows = 2
    $keyAreaW = $kw - 2 * $pad
    $keyH = ($kh - 2 * $pad - 2 * $gap) / 3
    $keyW = ($keyAreaW - ($cols - 1) * $gap) / $cols
    $radius = [Math]::Max(0.5, 5 * $s)
    for ($r = 0; $r -lt $rows; $r++) {
        for ($c = 0; $c -lt $cols; $c++) {
            $x = $kx + $pad + $c * ($keyW + $gap)
            $y = $ky + $pad + $r * ($keyH + $gap)
            $g.FillPath($keyBrush, (RoundedRect $x $y $keyW $keyH $radius))
        }
    }
    # Space bar across the middle of the bottom row.
    $spaceW = $keyAreaW * 0.6
    $g.FillPath($keyBrush, (RoundedRect ($kx + ($kw - $spaceW) / 2) ($ky + $pad + 2 * ($keyH + $gap)) $spaceW $keyH $radius))

    $g.Dispose()
    return $bmp
}

# Classic icon image: BITMAPINFOHEADER (height doubled for the mask), bottom-up BGRA pixels, then an
# all-zero 1-bit AND mask (transparency comes from the alpha channel).
function ToDib([System.Drawing.Bitmap]$bmp) {
    $n = $bmp.Width
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([uint32]40); $w.Write([int32]$n); $w.Write([int32]($n * 2))
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]0)
    $w.Write([uint32]($n * $n * 4)); $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($y = $n - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $n; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $maskRow = [int]([Math]::Ceiling($n / 32.0) * 4)
    $w.Write((New-Object byte[] ($maskRow * $n)))
    $w.Flush()
    return , $ms.ToArray()
}

# PNG only for 256px (where Windows expects it); bitmaps for the rest, which every icon reader handles.
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = foreach ($size in $sizes) {
    $bmp = Render $size
    if ($size -eq 256) {
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Save((Join-Path $OutDir 'PeripheralHub.png'), [System.Drawing.Imaging.ImageFormat]::Png)
        $data = $ms.ToArray()
    } else {
        $data = ToDib $bmp
    }
    $bmp.Dispose()
    , $data
}

# ICO container: 6-byte header, a 16-byte directory entry per image, then the image data.
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$i].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$i].Length
}
foreach ($png in $pngs) { $w.Write($png) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $OutDir 'PeripheralHub.ico'), $out.ToArray())
"Wrote $(Join-Path $OutDir 'PeripheralHub.ico') ($($sizes -join ', ') px)"
