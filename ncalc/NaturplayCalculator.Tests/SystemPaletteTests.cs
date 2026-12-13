using System;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Animation;
using Xunit;

namespace NaturplayCalculator.Tests;

// The Windows host resolves the surface's AppKit roles here.
public sealed class SystemPaletteTests
{
    private static readonly AccentShades Accent = new(new PaintColor(255, 0, 120, 212), new PaintColor(255, 0, 90, 158), new PaintColor(255, 153, 235, 255));
    private static readonly ContrastColors Contrast = new(new PaintColor(255, 0, 0, 0), new PaintColor(255, 255, 255, 255),
        new PaintColor(255, 26, 235, 255), new PaintColor(255, 0, 0, 0), new PaintColor(255, 63, 242, 63),
        new PaintColor(255, 0, 0, 0), new PaintColor(255, 255, 255, 0));

    private static PaintColor Resolve(string role, bool dark) => SystemPalette.Resolve(role, dark, Accent);

    [Fact]
    public void EveryRoleResolvesInLightDarkAndHighContrastAppearances()
    {
        foreach (string role in SystemPalette.Roles)
        {
            Resolve(role, false); Resolve(role, true);
            SystemPalette.Resolve(role, true, Accent, Contrast);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => Resolve("unknownColor", false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SystemPalette.Resolve("unknownColor", false, Accent, Contrast));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FillTiersKeepTheirOrderSoAPressOutweighsAHover(bool dark)
    {
        byte pressed = Resolve("systemFillColor", dark).A, hover = Resolve("secondarySystemFillColor", dark).A, slot = Resolve("tertiarySystemFillColor", dark).A;
        Assert.True(pressed > hover && hover > slot && slot > 0, $"{pressed} > {hover} > {slot}");
        Assert.Equal(0, Resolve("clearColor", dark).A);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextStaysLegibleOnTheOpaqueWindowColor(bool dark)
    {
        var window = Resolve("windowBackgroundColor", dark);
        Assert.Equal(255, window.A);
        Assert.True(ContrastRatio(Over(Resolve("labelColor", dark), window), window) >= 7);
        Assert.True(ContrastRatio(Over(Resolve("secondaryLabelColor", dark), window), window) >= 3);
        Assert.True(ContrastRatio(Over(Resolve("textColor", dark), Resolve("textBackgroundColor", dark)), Resolve("textBackgroundColor", dark)) >= 15);
        // The seal's white figure reads as large text on the red key.
        Assert.True(ContrastRatio(Resolve("whiteColor", dark), Resolve("systemRedColor", dark)) >= 3);
    }

    [Fact]
    public void TheAccentFollowsTheWindowsShadeForEachTheme()
    {
        Assert.Equal(Accent.Dark1, Resolve("controlAccentColor", false));
        Assert.Equal(Accent.Light2, Resolve("controlAccentColor", true));
        // A pale opaque tint: 30% accent over white keeps dark glyphs readable when selected.
        Assert.Equal(new PaintColor(255, 179, 215, 242), Resolve("selectedTextBackgroundColor", false));
        var darkSelection = Resolve("selectedTextBackgroundColor", true);
        Assert.Equal(255, darkSelection.A);
        Assert.True(ContrastRatio(Resolve("labelColor", true) with { A = 255 }, darkSelection) >= 4.5);
        Assert.Equal(128, Resolve("keyboardFocusIndicatorColor", false).A);
    }

    [Fact]
    public void HighContrastReplacesEveryRoleWithTheThemesOwnColors()
    {
        PaintColor Hc(string role) => SystemPalette.Resolve(role, false, Accent, Contrast);
        Assert.Equal(Contrast.WindowText, Hc("labelColor"));
        Assert.Equal(Contrast.WindowText, Hc("secondaryLabelColor"));
        Assert.Equal(Contrast.GrayText, Hc("placeholderTextColor"));
        Assert.Equal(Contrast.Window, Hc("windowBackgroundColor"));
        Assert.Equal(Contrast.ButtonFace, Hc("controlColor"));
        Assert.Equal(Contrast.Highlight, Hc("systemRedColor"));
        Assert.Equal(Contrast.HighlightText, Hc("whiteColor"));
        Assert.Equal(Contrast.Highlight, Hc("controlAccentColor"));
        Assert.Equal(Contrast.Hotlight, Hc("systemOrangeColor"));
        Assert.Equal(0, Hc("clearColor").A);
    }

    private static PaintColor Over(PaintColor top, PaintColor bottom)
    {
        double a = top.A / 255.0;
        byte Mix(byte t, byte b) => (byte)Math.Round(t * a + b * (1 - a));
        return new PaintColor(255, Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    // WCAG 2 relative luminance contrast.
    private static double ContrastRatio(PaintColor a, PaintColor b)
    {
        static double Channel(byte value)
        {
            double c = value / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        static double Luminance(PaintColor c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
