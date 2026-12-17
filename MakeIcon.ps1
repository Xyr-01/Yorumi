# Original Yorumi crescent and star, rendered at each Windows icon size.
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
foreach ($variant in @('Jade','Rose')) {
$frames = @()
$colors = if ($variant -eq 'Jade') {@('#076B85','#362363','#A5FFE3')} else {@('#B12C60','#362363','#FFD0DC')}
$bg = [Windows.Media.LinearGradientBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($colors[0]),[Windows.Media.ColorConverter]::ConvertFromString($colors[1]),65)
$spark = [Windows.Media.SolidColorBrush]::new([Windows.Media.ColorConverter]::ConvertFromString($colors[2]))
$moon = [Windows.Media.Geometry]::Parse('M 54,21 A 31,31 0 1 0 80,64 A 27,27 0 0 1 54,21 Z')
$star = [Windows.Media.Geometry]::Parse('M 70,18 Q 72,32 84,34 Q 72,36 70,50 Q 68,36 56,34 Q 68,32 70,18 Z')
foreach ($n in @(16,20,24,32,40,48,64,96,128,256)) {
    $drawing = [Windows.Media.DrawingVisual]::new()
    $context = $drawing.RenderOpen()
    $context.PushTransform([Windows.Media.ScaleTransform]::new($n/100.0,$n/100.0))
    $context.DrawEllipse($bg,$null,[Windows.Point]::new(50,50),50,50)
    $context.DrawGeometry([Windows.Media.Brushes]::White,$null,$moon)
    $context.DrawGeometry($spark,$null,$star)
    $context.Pop()
    $context.Close()
    $pixels = [Windows.Media.Imaging.RenderTargetBitmap]::new($n,$n,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $pixels.Render($drawing)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($pixels))
    $mem = [IO.MemoryStream]::new()
    try { $encoder.Save($mem); $bytes = $mem.ToArray() } finally { $mem.Dispose() }
    [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot "build\$variant-$n.png"),$bytes)
    $frames += [PSCustomObject]@{Side=$n; Bytes=$bytes}
}
$out = [IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot "build\$variant.ico")))
try {
    $out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$frames.Length)
    $at = 6 + 16 * $frames.Length
    foreach ($frame in $frames) {
        $out.Write([byte]($frame.Side % 256)); $out.Write([byte]($frame.Side % 256)); $out.Write([uint16]0)
        $out.Write([uint16]1); $out.Write([uint16]32)
        $out.Write([uint32]$frame.Bytes.Length); $out.Write([uint32]$at)
        $at += $frame.Bytes.Length
    }
    foreach ($frame in $frames) { $out.Write([byte[]]$frame.Bytes) }
} finally { $out.Dispose() }

}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'src\profile\Ruby.ico') -Destination (Join-Path $PSScriptRoot 'build\app.ico')
