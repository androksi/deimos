# Draws the app icon: a globe linking two speech bubbles in different languages.
# Writes src\deimos.ico (16-256 px) and ..\docs\icon.png.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot
$dark = [Drawing.Color]::FromArgb(255, 23, 24, 26); $yellow = [Drawing.Color]::FromArgb(255, 255, 210, 63); $white = [Drawing.Color]::FromArgb(255, 242, 242, 238)

function New-Rounded([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
  $p = New-Object Drawing.Drawing2D.GraphicsPath; $d = 2 * $r
  $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90); $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure(); $p
}

function Add-Bubble($g, [single]$x, [single]$y, [single]$w, [single]$h, $tail, $color, [string]$letter, [string]$font, [single]$em, [single]$gap) {
  $body = New-Rounded $x $y $w $h ($h * 0.3)
  $t = New-Object Drawing.Drawing2D.GraphicsPath; $t.AddPolygon([Drawing.PointF[]]$tail)
  $cut = New-Object Drawing.Pen $dark, ($gap * 2); $cut.LineJoin = 'Round'
  $g.DrawPath($cut, $body); $g.DrawPath($cut, $t)                       # dark gap so the bubble sits in front of the globe
  $fill = New-Object Drawing.SolidBrush $color; $g.FillPath($fill, $body); $g.FillPath($fill, $t)
  if ($letter) {
    # Centre on the drawn shape of the letter, not on its font box.
    $l = New-Object Drawing.Drawing2D.GraphicsPath
    $l.AddString($letter, (New-Object Drawing.FontFamily $font), 1, $em, (New-Object Drawing.PointF 0, 0), [Drawing.StringFormat]::GenericTypographic)
    $b = $l.GetBounds(); $m = New-Object Drawing.Drawing2D.Matrix
    $m.Translate($x + $w / 2 - $b.X - $b.Width / 2, $y + $h / 2 - $b.Y - $b.Height / 2); $l.Transform($m)
    $g.FillPath((New-Object Drawing.SolidBrush $dark), $l)
  }
}

function New-Icon([int]$size) {
  $bmp = New-Object Drawing.Bitmap $size, $size; $g = [Drawing.Graphics]::FromImage($bmp)
  $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'; $g.ScaleTransform($size / 256, $size / 256)
  $small = $size -le 32
  $g.FillPath((New-Object Drawing.SolidBrush $dark), (New-Rounded 0 0 256 256 56))
  $line = New-Object Drawing.Pen $yellow, $(if ($small) { 18 } else { 9 })
  $c = if ($small) { 114 } else { 128 }; $r = if ($small) { 88 } else { 78 }
  $g.DrawEllipse($line, $c - $r, $c - $r, 2 * $r, 2 * $r)
  $m = $r * 0.45; $g.DrawEllipse($line, $c - $m, $c - $r, 2 * $m, 2 * $r)
  if ($small) { $g.DrawLine($line, $c - $r, $c, $c + $r, $c) }
  else {
    $g.DrawLine($line, $c, $c - $r, $c, $c + $r)
    foreach ($y in -0.42, 0, 0.42) { $half = $r * [math]::Sqrt(1 - $y * $y); $g.DrawLine($line, $c - $half, $c + $y * $r, $c + $half, $c + $y * $r) }
  }
  $p = { param($x, $y) New-Object Drawing.PointF $x, $y }
  if ($small) {
    # Too small for letters: one clean globe with a single speech bubble.
    Add-Bubble $g 128 134 112 82 @((& $p 190 200), (& $p 222 200), (& $p 222 244)) $white '' '' 0 14
  } else {
    Add-Bubble $g 20 24 98 82 @((& $p 72 96), (& $p 102 96), (& $p 108 128)) $white 'A' 'Segoe UI' 72 8
    Add-Bubble $g 138 150 98 82 @((& $p 154 160), (& $p 184 160), (& $p 148 128)) $yellow ([string][char]0x6587) 'Microsoft YaHei' 60 8
  }
  $g.Dispose(); $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256; $images = @()
foreach ($s in $sizes) { $ms = New-Object IO.MemoryStream; $b = New-Icon $s; $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $images += , $ms.ToArray(); $b.Dispose() }
$o = New-Object IO.MemoryStream; $w = New-Object IO.BinaryWriter $o
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count); $offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
  $d = [byte]($sizes[$i] % 256); $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset); $offset += $images[$i].Length
}
foreach ($i in $images) { $w.Write($i) }; $w.Flush()
[IO.File]::WriteAllBytes("$root\src\deimos.ico", $o.ToArray())
New-Item -ItemType Directory -Force "$root\..\docs" | Out-Null
$big = New-Icon 512; $big.Save("$root\..\docs\icon.png"); $big.Dispose()
if ($args[0]) { # contact sheet for checking the small sizes
  $sheet = New-Object Drawing.Bitmap 1100, 540; $g = [Drawing.Graphics]::FromImage($sheet); $g.Clear([Drawing.Color]::FromArgb(255, 200, 205, 210)); $g.InterpolationMode = 'NearestNeighbor'; $g.PixelOffsetMode = 'Half'
  $b = New-Icon 512; $g.DrawImage($b, 10, 14, 512, 512); $x = 540
  foreach ($s in 16, 24, 32, 48) { $b = New-Icon $s; $g.DrawImage($b, $x, 20, $s, $s); $x += $s + 20 }
  $x = 540; $y = 100; foreach ($s in 16, 24, 32, 48) { $b = New-Icon $s; $g.DrawImage($b, $x, $y, 200, 200); $x += 215; if ($x -gt 800) { $x = 540; $y += 215 } }
  $sheet.Save($args[0])
}
