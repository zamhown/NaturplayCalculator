#nullable enable
using System;

namespace NaturplayCalculator.Presentation.Layout;

/// <summary>
/// A rectangle aligned to whole device pixels. An edge that falls between pixels is
/// smeared into gray; aligned, a rule or a placeholder block keeps crisp edges at any scale.
/// </summary>
public readonly record struct PixelFrame(double Left, double Top, double Right, double Bottom, double Stroke)
{
    /// <summary>A solid bar, such as a fraction rule or a placeholder block, on whole device pixels and at
    /// least one pixel thick.</summary>
    /// <param name="scale">Device pixels per local unit.</param>
    /// <param name="originX">Device position of the local origin.</param>
    /// <param name="originY">Device position of the local origin.</param>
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
