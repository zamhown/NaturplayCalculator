#nullable enable
using System;

namespace NaturplayCalculator.Presentation.Layout;

/// <summary>
/// A hairline frame aligned to whole device pixels. A thin stroke that falls
/// between pixels is smeared into gray on some sides and not others; aligned,
/// all four sides keep one crisp, equal weight at any scale.
/// </summary>
public readonly record struct PixelFrame(double Left, double Top, double Right, double Bottom, double Stroke)
{
    /// <param name="scale">Device pixels per local unit.</param>
    /// <param name="originX">Device position of the local origin.</param>
    /// <param name="originY">Device position of the local origin.</param>
    public static PixelFrame Align(double left, double top, double right, double bottom, double stroke,
        double scale, double originX, double originY)
    {
        if (!(scale > 0)) return new PixelFrame(left, top, right, bottom, stroke);
        double line = Whole(stroke, scale);
        double x = Grid(left, originX, scale), y = Grid(top, originY, scale);
        // The size is rounded as a whole, so identical frames stay identical at
        // any sub-pixel position, with at least one pixel of hollow inside.
        double minimum = 2 * line + 1 / scale;
        return new PixelFrame(x, y, x + Math.Max(Whole(right - left, scale), minimum), y + Math.Max(Whole(bottom - top, scale), minimum), line);
    }

    /// <summary>A solid bar, such as a fraction rule, on whole device pixels and at
    /// least one pixel thick.</summary>
    public static PixelFrame Bar(double left, double top, double right, double bottom, double scale, double originX, double originY)
    {
        if (!(scale > 0)) return new PixelFrame(left, top, right, bottom, bottom - top);
        double x = Grid(left, originX, scale), y = Grid(top, originY, scale), thickness = Whole(bottom - top, scale);
        return new PixelFrame(x, y, x + Math.Max(Whole(right - left, scale), 1 / scale), y + thickness, thickness);
    }

    private static double Grid(double value, double origin, double scale) =>
        (Math.Round(origin + value * scale, MidpointRounding.AwayFromZero) - origin) / scale;

    private static double Whole(double length, double scale) =>
        Math.Max(1, Math.Round(length * scale, MidpointRounding.AwayFromZero)) / scale;
}
