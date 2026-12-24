# Draws launcher.ico (own artwork, the same mark as in the title bar).
Add-Type -AssemblyName PresentationCore, PresentationFramework, WindowsBase
$images = foreach ($size in 16, 24, 32, 48, 64, 128, 256) {
  $visual = New-Object Windows.Media.DrawingVisual
  $c = $visual.RenderOpen()
  $dark = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb(0x12, 0x13, 0x16))
  $amber = New-Object Windows.Media.SolidColorBrush ([Windows.Media.Color]::FromRgb(0xF4, 0xA7, 0x2C))
  $c.DrawRoundedRectangle($dark, $null, (New-Object Windows.Rect 0, 0, $size, $size), $size * 0.18, $size * 0.18)
  $c.DrawRectangle($amber, $null, (New-Object Windows.Rect ($size * 0.12), ($size * 0.78), ($size * 0.76), ($size * 0.08)))
  $face = New-Object Windows.Media.Typeface (New-Object Windows.Media.FontFamily 'Segoe UI'), ([Windows.FontStyles]::Normal), ([Windows.FontWeights]::Black), ([Windows.FontStretches]::Normal)
  $text = New-Object Windows.Media.FormattedText 'LR', ([Globalization.CultureInfo]::InvariantCulture), ([Windows.FlowDirection]::LeftToRight), $face, ($size * 0.5), ([Windows.Media.Brushes]::White), 1.0
  $c.DrawText($text, (New-Object Windows.Point (($size - $text.Width) / 2), ($size * 0.05)))
  $c.Close()
  $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
  $bitmap.Render($visual)
  $png = New-Object Windows.Media.Imaging.PngBitmapEncoder
  $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
  $stream = New-Object IO.MemoryStream
  $png.Save($stream)
  [pscustomobject]@{ Size = $size; Data = $stream.ToArray() }
}
$out = New-Object IO.MemoryStream
$w = New-Object IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$at = 6 + 16 * $images.Count
foreach ($i in $images) {
  $w.Write([byte]($i.Size % 256)); $w.Write([byte]($i.Size % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
  $w.Write([uint32]$i.Data.Length); $w.Write([uint32]$at); $at += $i.Data.Length
}
foreach ($i in $images) { $w.Write([byte[]]$i.Data) }
[IO.File]::WriteAllBytes("$PSScriptRoot\launcher.ico", $out.ToArray())
