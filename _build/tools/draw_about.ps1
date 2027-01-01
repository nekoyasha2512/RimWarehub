# 用模組自己的貼圖畫 About/Preview.png（640×360）與 About/ModIcon.png（64×64）。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File draw_about.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$mod = (Resolve-Path "$PSScriptRoot\..\..").Path
$tex = "$mod\Textures\RimWarehub\Buildings"
function New-Color($r, $g, $b, $a = 255) { [Drawing.Color]::FromArgb($a, $r, $g, $b) }
function New-Canvas($w, $h) {
    $script:bmp = New-Object Drawing.Bitmap $w, $h
    $script:g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.TextRenderingHint = 'AntiAlias'
}
function Add-Rect($x, $y, $w, $h, $c) { $b = New-Object Drawing.SolidBrush $c; $g.FillRectangle($b, [single]$x, [single]$y, [single]$w, [single]$h); $b.Dispose() }
function Add-Building($name, $x, $y, $size) {
    $i = [Drawing.Image]::FromFile("$tex\$name\${name}_south.png")
    $g.DrawImage($i, [single]$x, [single]$y, [single]($size * $i.Width / $i.Height), [single]$size); $i.Dispose()
}
function Add-Text($s, $font, $size, $x, $y, $c) {
    $f = New-Object Drawing.Font $font, $size, ([Drawing.FontStyle]::Bold), ([Drawing.GraphicsUnit]::Pixel)
    $b = New-Object Drawing.SolidBrush $c; $g.DrawString($s, $f, $b, [single]$x, [single]$y); $f.Dispose(); $b.Dispose()
}

New-Canvas 640 360
Add-Rect 0 0 640 360 (New-Color 104 72 48)
for ($c = 0; $c -lt 20; $c++) {
    if ($c % 2) { Add-Rect ($c * 32) 100 32 260 (New-Color 98 67 44) }
    Add-Rect ($c * 32) 100 1.5 260 (New-Color 78 52 34)
    Add-Rect ($c * 32) (130 + ($c * 83) % 220) 32 1.5 (New-Color 78 52 34)
}
Add-Rect 0 0 640 100 (New-Color 52 56 64)
Add-Rect 0 92 640 8 (New-Color 34 37 43)
Add-Rect 0 100 640 10 (New-Color 0 0 0 70)
Add-Text 'RimWarehub' 'Segoe UI' 48 20 6 (New-Color 240 236 226)
Add-Text '邊緣倉儲' 'Microsoft JhengHei' 24 25 59 (New-Color 120 225 210)
Add-Building 'Terminal' 500 24 120
$size = 112; $left = 40
$rows = @(@('GeneralCabinetLarge', 'ArmoryCabinet', 'WardrobeCabinet', 'ArmorCabinet'), @('FridgeCabinet', 'MiscCabinet', 'GeneralCabinet', 'LoadingCabinet', 'Controller'))
for ($r = 0; $r -lt 2; $r++) {
    $x = $left; $y = 116 + $r * 120
    foreach ($n in $rows[$r]) {
        $w = if ($n -eq 'GeneralCabinetLarge') { 2 * $size } else { $size }
        Add-Rect ($x + 6) ($y + $size - 8) ($w - 4) 11 (New-Color 0 0 0 80)
        Add-Building $n $x $y $size
        $x += $w
    }
}
$bmp.Save("$mod\About\Preview.png", [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()

New-Canvas 64 64
$g.Clear([Drawing.Color]::Transparent)
Add-Building 'GeneralCabinet' 0 0 64
$bmp.Save("$mod\About\ModIcon.png", [Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
