using SkiaSharp;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>The ink of a text run in the font that draws it.</summary>
internal static class InkMeter
{
    /// <returns>The advance, and the ink box around the origin on the baseline; y grows downwards.</returns>
    public static (double Advance, double Left, double Top, double Right, double Bottom) Measure(string text, string family, ushort weight, double size)
    {
        using var typeface = SKTypeface.FromFamilyName(family,
            new SKFontStyle((SKFontStyleWeight)weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright));
        using var font = new SKFont(typeface, (float)size) { Subpixel = true };
        float advance = font.MeasureText(text, out var ink);
        return (advance, ink.Left, ink.Top, ink.Right, ink.Bottom);
    }
}
