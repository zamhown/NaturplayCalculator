using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>The ink of a text run in the font that draws it, measured by DirectWrite like the text itself.</summary>
internal static class InkMeter
{
    /// <returns>The advance, and the ink box around the origin on the baseline; y grows downwards.</returns>
    public static (double Advance, double Left, double Top, double Right, double Bottom) Measure(string text, string family, ushort weight, double size)
    {
        // A known baseline: ink extents relative to it are independent of line spacing.
        using var format = new CanvasTextFormat
        {
            FontFamily = family, FontSize = (float)size, FontWeight = new Windows.UI.Text.FontWeight(weight),
            LineSpacingMode = CanvasLineSpacingMode.Uniform, LineSpacing = (float)size * 2, LineSpacingBaseline = (float)size,
            WordWrapping = CanvasWordWrapping.NoWrap
        };
        using var layout = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), text, format, 0, 0);
        var ink = layout.DrawBounds;
        return (layout.LayoutBounds.Width, ink.X, ink.Y - size, ink.Right, ink.Bottom - size);
    }
}
