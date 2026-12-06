using System;
using System.Linq;
using NaturplayCalculator.Presentation.Layout;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class PixelFrameTests
{
    private const double Tolerance = 1e-6;

    [Theory]
    [InlineData(1.0, 0.0, 0.0)]
    [InlineData(2.0, 0.3, 0.7)]
    [InlineData(1.74, 12.25, 3.5)]
    [InlineData(3.0, 101.9, 47.1)]
    public void PlaceholderFramesLandOnWholeDevicePixelsWithOneEqualStroke(double scale, double originX, double originY)
    {
        foreach (var (left, top, width, height, stroke) in new[] { (0.37, 1.2, 9.4, 13.1, 1.05), (5.5, 2.25, 4.1, 6.3, .6), (12.0, 0.0, 20.3, 30.7, 1.6) })
        {
            var frame = PixelFrame.Align(left, top, left + width, top + height, stroke, scale, originX, originY);
            foreach (double edge in new[] { originX + frame.Left * scale, originX + frame.Right * scale, originY + frame.Top * scale, originY + frame.Bottom * scale })
                Near(Math.Round(edge), edge);
            double device = frame.Stroke * scale;
            Near(Math.Round(device), device);
            Assert.True(device >= 1 - Tolerance, $"stroke {device} device pixels");
            // Alignment moves an edge by at most half a device pixel.
            Assert.True(Math.Abs(frame.Left - left) * scale <= .5 + Tolerance);
            Assert.True(Math.Abs(frame.Top - top) * scale <= .5 + Tolerance);
            // The frame keeps a visible hollow inside its two strokes.
            Assert.True((frame.Right - frame.Left) * scale >= 2 * device + 1 - Tolerance);
            Assert.True((frame.Bottom - frame.Top) * scale >= 2 * device + 1 - Tolerance);
        }
    }

    [Fact]
    public void IdenticalFramesKeepOnePixelSizeAtEverySubPixelPosition()
    {
        var sizes = new[] { 0.0, .25, .5, .75, .9 }.Select(phase =>
        {
            var frame = PixelFrame.Align(.2, .3, .2 + 9.37, .3 + 12.41, 1, 2, phase, phase);
            return (Math.Round((frame.Right - frame.Left) * 2, 6), Math.Round((frame.Bottom - frame.Top) * 2, 6));
        }).Distinct().ToArray();
        Assert.Single(sizes);
    }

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
    public void WithoutAKnownDeviceGridTheFrameIsUnchanged()
    {
        var frame = PixelFrame.Align(.3, .4, 5.1, 7.9, .9, 0, 0, 0);
        Assert.Equal(new PixelFrame(.3, .4, 5.1, 7.9, .9), frame);
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"Expected {expected}, actual {actual}");
}
