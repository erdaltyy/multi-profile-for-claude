# Uygulama simgesini çizer: turuncu zemin üzerinde iki profil. Çıktı: src\simge.ico
# -Magaza <klasör>: Microsoft Store paketinin simgelerini de oraya yazar.
param([string]$Preview, [string]$Magaza, [string]$Logo)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

function New-Brush([string]$hex) { [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($hex)) }

# fill: simgenin kareyi ne kadar doldurduğu (döşemelerde kenar boşluğu kalır)
function Get-Frame([int]$size, [double]$fill = 1) {
    $dv = [Windows.Media.DrawingVisual]::new()
    $dc = $dv.RenderOpen()
    $k = $size * $fill / 256; $gapSide = $size * (1 - $fill) / 2
    $dc.PushTransform([Windows.Media.MatrixTransform]::new($k, 0, 0, $k, $gapSide, $gapSide))
    $bg = [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString('#D9774F'), [Windows.Media.ColorConverter]::ConvertFromString('#A8482A'), 90)
    $box = [Windows.Rect]::new(8, 8, 240, 240)
    $dc.DrawRoundedRectangle($bg, $null, $box, 56, 56)
    $dc.PushClip([Windows.Media.RectangleGeometry]::new($box, 56, 56))
    # Arkadaki profil
    $back = New-Brush '#F3C3AA'
    $dc.DrawEllipse($back, $null, [Windows.Point]::new(172, 92), 31, 31)
    $dc.DrawRoundedRectangle($back, $null, [Windows.Rect]::new(118, 134, 108, 140), 52, 52)
    # Öndeki profil, zemin renginde bir boşlukla ayrılır
    $gap = [Windows.Media.Pen]::new((New-Brush '#BF5F3B'), 22)
    $front = New-Brush '#FFFFFF'
    $head = [Windows.Media.EllipseGeometry]::new([Windows.Point]::new(102, 104), 39, 39)
    $body = [Windows.Media.RectangleGeometry]::new([Windows.Rect]::new(36, 156, 132, 150), 62, 62)
    foreach ($g in $head, $body) { $dc.DrawGeometry($null, $gap, $g) }
    foreach ($g in $head, $body) { $dc.DrawGeometry($front, $null, $g) }
    $dc.Pop(); $dc.Pop(); $dc.Close()
    $bmp = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($dv)
    $enc = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = [IO.MemoryStream]::new(); $enc.Save($ms)
    , $ms.ToArray()
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = foreach ($s in $sizes) { , (Get-Frame $s) }
$out = [IO.MemoryStream]::new(); $w = [IO.BinaryWriter]::new($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $b = [byte]($sizes[$i] % 256)
    $w.Write($b); $w.Write($b); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$frames[$i].Length); $w.Write([uint32]$offset)
    $offset += $frames[$i].Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f) }
[IO.File]::WriteAllBytes("$PSScriptRoot\src\simge.ico", $out.ToArray())
if ($Preview) { [IO.File]::WriteAllBytes($Preview, $frames[-1]); [IO.File]::WriteAllBytes(($Preview -replace '\.png$', '-32.png'), $frames[3]) }
"simge.ico: $($sizes.Count) boyut, $($out.Length) bayt"
if ($Magaza) {
    New-Item -ItemType Directory -Force $Magaza | Out-Null
    $write = { param($name, $size, $fill) [IO.File]::WriteAllBytes((Join-Path $Magaza $name), (Get-Frame $size $fill)) }
    foreach ($scale in 100, 125, 150, 200, 400) {
        foreach ($a in @('Square44x44Logo', 44, 1), @('Square150x150Logo', 150, 0.6), @('StoreLogo', 50, 1)) {
            & $write "$($a[0]).scale-$scale.png" ([int][Math]::Floor($a[1] * $scale / 100 + 0.5)) $a[2]
        }
    }
    foreach ($t in 16, 20, 24, 30, 32, 36, 40, 48, 60, 64, 72, 80, 96, 256) {
        & $write "Square44x44Logo.targetsize-$t.png" $t 1
        & $write "Square44x44Logo.targetsize-${t}_altform-unplated.png" $t 1
        & $write "Square44x44Logo.targetsize-${t}_altform-lightunplated.png" $t 1
    }
}
if ($Logo) { [IO.File]::WriteAllBytes($Logo, (Get-Frame 300)) } # mağaza sayfasındaki simge
