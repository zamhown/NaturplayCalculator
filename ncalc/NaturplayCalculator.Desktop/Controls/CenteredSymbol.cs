using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>Centers a standalone symbol's ink, rather than its font's line box.
/// A behavior of a plain TextBlock: WinUI seals TextBlock.</summary>
internal static class CenteredSymbol
{
    private sealed class Ink
    {
        public (double Height, double Baseline, double Size, string Family, ushort Weight, string Text) Measured;
        public double Width;
    }
    private static readonly ConditionalWeakTable<TextBlock, Ink> Symbols = new();

    public static TextBlock Create()
    {
        var label = new TextBlock { TextAlignment = Microsoft.UI.Xaml.TextAlignment.Center };
        var ink = new Ink();
        Symbols.Add(label, ink);
        label.LayoutUpdated += (_, _) => AlignInk(label, ink);
        return label;
    }

    /// <summary>The symbol's ink width, once it has been measured; 0 for other text.</summary>
    public static double InkWidth(TextBlock label) => Symbols.TryGetValue(label, out var ink) ? ink.Width : 0;

    private static void AlignInk(TextBlock label, Ink state)
    {
        if (label.ActualHeight <= 0 || label.BaselineOffset <= 0 || string.IsNullOrEmpty(label.Text)) return;
        var current = (label.ActualHeight, label.BaselineOffset, label.FontSize, label.FontFamily.Source, label.FontWeight.Weight, label.Text);
        if (current == state.Measured) return;
        state.Measured = current;

        var ink = InkMeter.Measure(label.Text, label.FontFamily.Source, label.FontWeight.Weight, label.FontSize);
        state.Width = ink.Right - ink.Left;
        // BaselineOffset comes from the arranged text. Viewbox subsequently
        // scales both the glyph and this correction, including in narrow keys.
        label.RenderTransform = new TranslateTransform
        {
            X = (ink.Advance - ink.Left - ink.Right) / 2,
            Y = label.ActualHeight / 2 - label.BaselineOffset - (ink.Top + ink.Bottom) / 2
        };
    }
}
