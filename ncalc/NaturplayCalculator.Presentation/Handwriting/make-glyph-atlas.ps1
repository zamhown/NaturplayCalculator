<#
.SYNOPSIS
Renders the glyphs of the formula fonts into glyph-atlas.gz.
.DESCRIPTION
A handwritten addition is read together with the formula already on the page. That formula
is drawn for the model from this atlas, in the fonts the page itself uses, so that reading
needs no graphics of the platform. Run on Windows after the fonts change; the result is
committed.
#>
[CmdletBinding()]
param([int]$Em = 64)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase
$fonts = Join-Path $PSScriptRoot '..\..\NaturplayCalculator\Assets\Fonts'
$ascii = -join (0x21..0x7E | ForEach-Object { [char]$_ })
$faces = @(
    @{ File = 'STIXTwoMath-Regular.otf'; Italic = 0; Characters = $ascii + [string][char]0x2212 + [char]0xD7 + [char]0xF7 + [char]0x22C5 + [char]0xB7 + [char]0x3C0 + [char]0x221E + [char]0xB1 + [char]0xB0 + [char]0x2032 },
    @{ File = 'STIXTwoText-Italic.otf'; Italic = 1; Characters = (-join ((0x41..0x5A) + (0x61..0x7A) | ForEach-Object { [char]$_ })) + [string][char]0x3C0 }
)
$memory = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $memory
$glyphs = New-Object Collections.Generic.List[object]
foreach ($face in $faces) {
    $typeface = New-Object Windows.Media.GlyphTypeface (New-Object Uri (Join-Path $fonts $face.File))
    foreach ($character in $face.Characters.ToCharArray()) {
        $index = [uint16]0
        if (-not $typeface.CharacterToGlyphMap.TryGetValue([int]$character, [ref]$index)) { continue }
        $outline = $typeface.GetGlyphOutline($index, $Em, $Em)
        if ($outline.Bounds.IsEmpty) { continue }
        # One pixel of margin keeps the antialiased edge.
        $left = [int][math]::Floor($outline.Bounds.X) - 1
        $top = [int][math]::Floor($outline.Bounds.Y) - 1
        $width = [int][math]::Ceiling($outline.Bounds.Right) + 1 - $left
        $height = [int][math]::Ceiling($outline.Bounds.Bottom) + 1 - $top
        $visual = New-Object Windows.Media.DrawingVisual
        $context = $visual.RenderOpen()
        $context.PushTransform((New-Object Windows.Media.TranslateTransform (-$left), (-$top)))
        $context.DrawGeometry([Windows.Media.Brushes]::Black, $null, $outline)
        $context.Pop(); $context.Close()
        $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $width, $height, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($visual)
        $pixels = New-Object byte[] ($width * $height * 4)
        $bitmap.CopyPixels($pixels, $width * 4, 0)
        $coverage = New-Object byte[] ($width * $height)
        for ($i = 0; $i -lt $coverage.Length; $i++) { $coverage[$i] = $pixels[$i * 4 + 3] }
        $glyphs.Add(@{ Character = [uint16]$character; Italic = [byte]$face.Italic; Advance = [single]($typeface.AdvanceWidths[$index] * $Em); Left = [int16]$left; Top = [int16]$top; Width = [uint16]$width; Height = [uint16]$height; Coverage = $coverage })
    }
}
$writer.Write([int]0x3141474E); $writer.Write([int]$Em); $writer.Write([int]$glyphs.Count)
foreach ($glyph in $glyphs) {
    $writer.Write([uint16]$glyph.Character); $writer.Write([byte]$glyph.Italic); $writer.Write([single]$glyph.Advance)
    $writer.Write([int16]$glyph.Left); $writer.Write([int16]$glyph.Top); $writer.Write([uint16]$glyph.Width); $writer.Write([uint16]$glyph.Height)
    $writer.Write([byte[]]$glyph.Coverage)
}
$writer.Flush()
$target = Join-Path $PSScriptRoot 'glyph-atlas.gz'
$file = [IO.File]::Create($target)
$gzip = New-Object IO.Compression.GZipStream $file, ([IO.Compression.CompressionLevel]::Optimal)
$memory.Position = 0; $memory.CopyTo($gzip); $gzip.Dispose(); $file.Dispose()
"$($glyphs.Count) glyphs at $Em pixels per em, $([math]::Round((Get-Item $target).Length / 1KB)) KB: $target"
