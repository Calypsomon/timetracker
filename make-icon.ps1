# Generates icon.ico: a dark rounded tile with a 3x3 GitHub-style heatmap.
Add-Type -AssemblyName System.Drawing

$levels = @('#161b22', '#0e4429', '#006d32', '#26a641', '#39d353')
$pattern = @(4, 2, 3,
             1, 4, 2,
             3, 1, 4)
$sizes = 16, 24, 32, 48, 64, 128, 256

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    if ($r -le 0) { $p.AddRectangle((New-Object System.Drawing.RectangleF $x, $y, $w, $h)); return $p }
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

$pngs = foreach ($s in $sizes) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)

    $bg = New-RoundRect 0 0 $s $s ([math]::Round($s * 0.2))
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#0d1117'))), $bg)

    $pad  = [math]::Max(2, [math]::Round($s * 0.16))
    $gap  = [math]::Max(1, [math]::Round($s * 0.06))
    $cell = [math]::Floor(($s - 2 * $pad - 2 * $gap) / 3)
    $off  = [math]::Floor(($s - (3 * $cell + 2 * $gap)) / 2)
    $rad  = if ($s -ge 32) { $cell * 0.22 } else { 0 }

    for ($i = 0; $i -lt 9; $i++) {
        $x = $off + ($i % 3) * ($cell + $gap)
        $y = $off + [math]::Floor($i / 3) * ($cell + $gap)
        $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml($levels[$pattern[$i]]))
        $g.FillPath($brush, (New-RoundRect $x $y $cell $cell $rad))
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    if ($s -eq 256) { $bmp.Save("$PSScriptRoot\icon-preview.png") }
    , $ms.ToArray()
}

# ICO container with PNG-compressed entries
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
foreach ($p in $pngs) { $w.Write($p) }
$w.Flush()
[System.IO.File]::WriteAllBytes("$PSScriptRoot\icon.ico", $out.ToArray())
"icon.ico geschrieben"
