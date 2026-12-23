# Dibuja el icono (un chip azul con un rayo amarillo) y lo guarda como .ico
param([string]$Out)
Add-Type -AssemblyName System.Drawing
# Cada tamaño tiene sus medidas en píxeles enteros, para que se vea nítido: lado, largo de las patas, borde, esquina cortada, ancho de pata y dónde va cada una
$sizes = @(16,2,1,2,2,@(4,10)), @(24,3,2,3,2,@(6,11,16)), @(32,4,2,4,2,@(9,15,21)), @(48,6,3,6,4,@(13,22,31)), @(64,8,3,9,4,@(18,30,42)), @(128,15,6,18,8,@(36,60,84)), @(256,30,12,36,16,@(72,120,168))
$cyan, $ink, $volt = @(22,181,207), @(14,10,20), @(252,238,10) | ForEach-Object { New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255,$_[0],$_[1],$_[2])) }
$pngs = foreach ($z in $sizes) {
  $s, $pin, $edge, $cut, $wide, $at = $z
  $b = New-Object Drawing.Bitmap $s,$s; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'Half'
  $poly = { param($a) ,[Drawing.PointF[]]($a | ForEach-Object { New-Object Drawing.PointF ([single]$_[0]),([single]$_[1]) }) }
  $body = { param($m, $c) $e = $s - $m; & $poly @(@($m,$m),@($e,$m),@($e,($e-$c)),@(($e-$c),$e),@($m,$e)) }
  foreach ($x in $at) { $g.FillRectangle($cyan,$x,0,$wide,$s); $g.FillRectangle($cyan,0,$x,$s,$wide) }
  $g.FillPolygon($cyan, (& $body $pin $cut)); $g.FillPolygon($ink, (& $body ($pin+$edge) ($cut-$edge*.6)))
  $k = ($s - 2*($pin+$edge)) / $(if ($s -le 32) { 54 } else { 61 })
  # Junto al reloj se ve a 16: ahí el rayo va punto a punto (fila, inicio y ancho)
  if ($s -eq 16) { foreach ($r in @(4,8,2),@(5,7,2),@(6,6,3),@(7,5,6),@(8,7,3),@(9,7,2),@(10,6,2),@(11,6,1)) { $g.FillRectangle($volt,$r[1],$r[0],$r[2],1) } }
  else { $g.FillPolygon($volt, (& $poly (@(58,24),@(30,54),@(47,54),@(40,77),@(70,46),@(53,46) | ForEach-Object { ,@(($s/2 + ($_[0]-50)*$k),($s/2 + ($_[1]-50.5)*$k)) }))) }
  $m = New-Object IO.MemoryStream; $b.Save($m,[Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $b.Dispose()
  ,@($s,$m.ToArray())
}
$fs = [IO.File]::Create($Out); $w = New-Object IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$pngs.Count); $off = 6 + 16*$pngs.Count
foreach ($e in $pngs) { $d=[byte]($e[0] % 256); $w.Write($d); $w.Write($d); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$e[1].Length); $w.Write([uint32]$off); $off += $e[1].Length }
foreach ($e in $pngs) { $w.Write([byte[]]$e[1]) }
$w.Close()
