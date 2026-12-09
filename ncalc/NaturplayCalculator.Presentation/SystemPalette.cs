#nullable enable
using System;
using System.Collections.Generic;
using NaturplayCalculator.Presentation.Animation;

namespace NaturplayCalculator.Presentation;

/// <summary>The user's accent color in the shades Windows derives from it.</summary>
public readonly record struct AccentShades(PaintColor Base, PaintColor Dark1, PaintColor Light2);

/// <summary>The colors of an active Windows high-contrast theme.</summary>
public readonly record struct ContrastColors(PaintColor Window, PaintColor WindowText, PaintColor Highlight,
    PaintColor HighlightText, PaintColor GrayText, PaintColor ButtonFace, PaintColor Hotlight);

/// <summary>
/// The calculator surface names its colors after AppKit's semantic roles, which the
/// macOS host reads from <c>NSColor</c>. Windows has no matching roles, so this
/// resolves the same tiers there: neutral ink and fills are translucent black or
/// white over the Acrylic material, as AppKit's are over its visual effect view, one
/// step stronger because Windows blends them without AppKit's vibrancy;
/// the accent follows the Windows accent color; a high-contrast theme replaces
/// every role with that theme's own colors.
/// </summary>
public static class SystemPalette
{
    private static PaintColor Black(double alpha) => new((byte)Math.Round(alpha * 255), 0, 0, 0);
    private static PaintColor White(double alpha) => new((byte)Math.Round(alpha * 255), 255, 255, 255);
    private static PaintColor Gray(byte value) => new(255, value, value, value);

    private static readonly Dictionary<string, (PaintColor Light, PaintColor Dark)> Neutral = new(StringComparer.Ordinal)
    {
        ["labelColor"] = (Black(.90), White(.92)),
        ["secondaryLabelColor"] = (Black(.55), White(.62)),
        ["tertiaryLabelColor"] = (Black(.259), White(.247)),
        ["textColor"] = (Gray(0), Gray(255)),
        ["placeholderTextColor"] = (Black(.247), White(.247)),
        ["disabledControlTextColor"] = (Black(.247), White(.247)),
        ["windowBackgroundColor"] = (Gray(236), Gray(50)),
        ["controlBackgroundColor"] = (Gray(255), Gray(30)),
        ["textBackgroundColor"] = (Gray(255), Gray(30)),
        ["controlColor"] = (Gray(255), White(.28)),
        ["separatorColor"] = (Black(.098), White(.098)),
        ["systemFillColor"] = (Black(.17), White(.17)),
        ["secondarySystemFillColor"] = (Black(.12), White(.12)),
        ["tertiarySystemFillColor"] = (Black(.06), White(.06)),
        ["systemRedColor"] = (new(255, 255, 59, 48), new(255, 255, 69, 58)),
        ["systemOrangeColor"] = (new(255, 255, 149, 0), new(255, 255, 159, 10)),
        ["whiteColor"] = (Gray(255), Gray(255)),
        ["clearColor"] = (default, default)
    };

    private static readonly string[] AccentRoles = { "controlAccentColor", "selectedTextBackgroundColor", "keyboardFocusIndicatorColor" };

    /// <summary>Every role the calculator surface uses.</summary>
    public static IReadOnlyCollection<string> Roles { get; } = [.. Neutral.Keys, .. AccentRoles];

    public static PaintColor Resolve(string role, bool dark, AccentShades accent, ContrastColors? contrast = null)
    {
        if (contrast is { } c) return Contrast(role, c);
        if (Neutral.TryGetValue(role, out var neutral)) return dark ? neutral.Dark : neutral.Light;
        return role switch
        {
            // Windows pairs its accent with each theme as AccentDark1 and AccentLight2.
            "controlAccentColor" => dark ? accent.Light2 : accent.Dark1,
            // A pale tint keeps selected glyphs legible, like AppKit's selection.
            "selectedTextBackgroundColor" => dark ? Blend(accent.Base, Gray(80), .5) : Blend(accent.Base, Gray(255), .3),
            "keyboardFocusIndicatorColor" => (dark ? accent.Light2 : accent.Dark1) with { A = 128 },
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported semantic color.")
        };
    }

    private static PaintColor Contrast(string role, ContrastColors c) => role switch
    {
        "labelColor" or "secondaryLabelColor" or "textColor" => c.WindowText,
        "tertiaryLabelColor" or "placeholderTextColor" or "disabledControlTextColor" or "separatorColor" => c.GrayText,
        "windowBackgroundColor" or "controlBackgroundColor" or "textBackgroundColor" => c.Window,
        "controlColor" or "secondarySystemFillColor" or "tertiarySystemFillColor" => c.ButtonFace,
        "systemFillColor" or "controlAccentColor" or "selectedTextBackgroundColor" or "keyboardFocusIndicatorColor" or "systemRedColor" => c.Highlight,
        "whiteColor" => c.HighlightText,
        "systemOrangeColor" => c.Hotlight,
        "clearColor" => default,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported semantic color.")
    };

    private static PaintColor Blend(PaintColor color, PaintColor under, double amount)
    {
        byte Mix(byte top, byte bottom) => (byte)Math.Round(top * amount + bottom * (1 - amount), MidpointRounding.AwayFromZero);
        return new PaintColor(255, Mix(color.R, under.R), Mix(color.G, under.G), Mix(color.B, under.B));
    }
}
