using System;
using System.Linq;
using NaturplayCalculator.Presentation.Layout;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class PixelFrameTests
{
    private const double Tolerance = 1e-6;

    [Theory]
    [InlineData(2.0, 0.3, 0.7, 1.08)]
    [InlineData(1.0, 0.0, 0.5, 0.4)]
    [InlineData(1.6, 3.3, 9.9, 1.9)]
    public void BarsKeepAWholePixelThicknessOnTheGrid(double scale, double originX, double originY, double thickness)
    {
        var bar = PixelFrame.Bar(4.3, 10.17, 20.6, 10.17 + thickness, scale, originX, originY);
        foreach (double edge in new[] { originX + bar.Left * scale, originX + bar.Right * scale, originY + bar.Top * scale, originY + bar.Bottom * scale })
            Near(Math.Round(edge), edge);
        double device = (bar.Bottom - bar.Top) * scale;
        Near(Math.Max(1, Math.Round(thickness * scale, MidpointRounding.AwayFromZero)), device);
        Assert.True(Math.Abs(bar.Top - 10.17) * scale <= .5 + Tolerance);
    }

    [Fact]
    public void WithoutAKnownDeviceGridABarIsUnchanged()
    {
        var frame = PixelFrame.Bar(.3, .4, 5.1, 7.9, 0, 0, 0);
        Assert.Equal(.3, frame.Left); Assert.Equal(.4, frame.Top); Assert.Equal(5.1, frame.Right); Assert.Equal(7.9, frame.Bottom);
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"Expected {expected}, actual {actual}");
}
