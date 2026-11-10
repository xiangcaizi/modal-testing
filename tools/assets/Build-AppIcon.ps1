param([string]$OutputDirectory = (Join-Path $PSScriptRoot '../../src/ModalTesting.Desktop/Assets'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$target = [IO.Path]::GetFullPath($OutputDirectory)
[IO.Directory]::CreateDirectory($target) | Out-Null
$frames = @()
# Reuse the app's existing vector waveform mark. No external assets or fonts.
foreach ($size in @(16, 24, 32, 48, 64, 128, 256)) {
    $visual = [Windows.Media.DrawingVisual]::new()
    $drawing = $visual.RenderOpen()
    $drawing.PushTransform([Windows.Media.ScaleTransform]::new($size / 32.0, $size / 32.0))
    $brush = [Windows.Media.BrushConverter]::new().ConvertFromString('#182D46')
    $drawing.DrawRoundedRectangle($brush, $null, [Windows.Rect]::new(0, 0, 32, 32), 6, 6)
    $pen = [Windows.Media.Pen]::new([Windows.Media.Brushes]::White, 1.7)
    $pen.StartLineCap = $pen.EndLineCap = [Windows.Media.PenLineCap]::Round
    $pen.LineJoin = [Windows.Media.PenLineJoin]::Round
    $drawing.DrawGeometry($null, $pen, [Windows.Media.Geometry]::Parse('M 3,17 L 7,17 10,9 14,25 18,6 22,22 25,17 29,17'))
    $drawing.Pop(); $drawing.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size, $size, 96, 96, [Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $buffer = [IO.MemoryStream]::new(); $encoder.Save($buffer)
    $frames += ,@($size, $buffer.ToArray()); $buffer.Dispose()
}
$stream = [IO.File]::Create((Join-Path $target 'ModalTesting.ico'))
$writer = [IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = if ($frame[0] -eq 256) { 0 } else { $frame[0] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$frame[1].Length); $writer.Write([uint32]$offset)
        $offset += $frame[1].Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame[1]) }
} finally { $writer.Dispose() }
[IO.File]::WriteAllBytes((Join-Path $target 'ModalTesting.png'), $frames[-1][1])
