using System;
using System.Collections.Generic;
using System.Linq;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Layout;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class SurfaceLayoutTests
{
    private const double Tolerance = 1e-6;

    [Theory]
    [InlineData(500, 748, SurfacePosture.Portrait)]
    [InlineData(500, 780, SurfacePosture.Portrait)]
    [InlineData(620, 780, SurfacePosture.Portrait)]
    [InlineData(1100, 950, SurfacePosture.Portrait)]
    [InlineData(300, 360, SurfacePosture.Portrait)]
    [InlineData(1000, 620, SurfacePosture.Landscape)]
    [InlineData(1728, 1021, SurfacePosture.Landscape)]
    [InlineData(480, 360, SurfacePosture.Landscape)]
    [InlineData(360, 800, SurfacePosture.Slim)]
    [InlineData(300, 640, SurfacePosture.Slim)]
    [InlineData(0, 0, SurfacePosture.Portrait)]
    [InlineData(500, 0, SurfacePosture.Portrait)]
    public void ClassifiesWindowsWithTheEstablishedBreakpoints(double width, double height, SurfacePosture expected)
    {
        Assert.Equal(expected, SurfaceLayout.Classify(width, height));
        Assert.Equal(expected, SurfaceLayout.Compute(width, height).Posture);
    }

    [Theory]
    [InlineData(500, 780, 1.0)]
    [InlineData(300, 360, 328.0 / 748)]
    [InlineData(1728, 1021, 989.0 / 748)]
    [InlineData(360, 1200, 360.0 / 320)]
    public void ScalesOneDesignSurfaceUniformlyToTheWindowBelowTheTitleBar(double width, double height, double scale)
    {
        var layout = SurfaceLayout.Compute(width, height);
        Near(scale, layout.Scale);
        Near(width / scale, layout.Width);
        Near((height - SurfaceLayout.TitleBarHeight) / scale, layout.Height);
    }

    [Fact]
    public void EveryWindowSizeKeepsEveryControlVisibleSeparateAndLargeEnoughToUse()
    {
        int checkedLayouts = 0;
        for (double width = 300; width <= 3400; width = Math.Ceiling(width * 1.045))
            for (double height = 360; height <= 2400; height = Math.Ceiling(height * 1.045))
            {
                AssertUsable(width, height);
                AssertUsable(width, height, symbolic: true);
                checkedLayouts++;
            }
        // The exact breakpoints are where a regression would first hide.
        foreach (double height in new double[] { 360, 480, 640, 780, 1000, 1400, 2000 })
        {
            double landscape = Math.Ceiling(height * 4 / 3), slim = Math.Floor((height - SurfaceLayout.TitleBarHeight) / 2);
            foreach (double width in new[] { landscape - 1, landscape, landscape + 1, slim - 1, slim, slim + 1 })
                if (width >= 300) AssertUsable(width, height);
        }
        Assert.True(checkedLayouts > 1000);
    }

    [Theory]
    [InlineData(1000, 620)]
    [InlineData(1400, 868)]
    [InlineData(1728, 1021)]
    [InlineData(2400, 900)]
    public void LandscapeWritesOnAFullHeightPageBesideOneComfortableInstrument(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        Assert.Equal(SurfacePosture.Landscape, layout.Posture);
        double instrument = Math.Min(layout.Navigation.X, layout.Keys.Min(key => key.Bounds.X));
        Assert.True(layout.Page.Right <= instrument + Tolerance);
        Near(0, layout.Page.Y);
        Near(layout.Height, layout.Page.Height);
        Assert.True(layout.Page.Width >= layout.Width * .45);
        // Cells are wider than tall but never slabs; the two wide keys are 0 and =.
        foreach (var key in layout.Keys.Where(key => key.Group != KeyGroup.Equals && key.Label != "0"))
            Assert.InRange(key.Bounds.Width / key.Bounds.Height, 1.1, 2.0);
    }

    [Fact]
    public void WideningALandscapeWindowGivesTheExtraRoomToThePage()
    {
        var standard = SurfaceLayout.Compute(1400, 868);
        var wide = SurfaceLayout.Compute(2600, 868);
        double grown = wide.Width - standard.Width;
        Assert.True(wide.Page.Width - standard.Page.Width >= grown * .9);
        Near(Row(standard, "7"), Row(wide, "7"));
        Assert.True(wide.FormulaScale >= standard.FormulaScale);

        static double Row(SurfaceLayout layout, string label) => layout.Keys.Single(key => key.Label == label).Bounds.Height;
    }

    [Theory]
    [InlineData(900, 1000)]
    [InlineData(1150, 900)]
    [InlineData(1400, 868)]
    [InlineData(1728, 1021)]
    [InlineData(2600, 1500)]
    [InlineData(500, 1200)]
    public void LargeWindowsKeepTheInstrumentAtAComfortableSizeAndGiveThePageTheRest(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        var keys = layout.Keys.Where(key => key.Group != KeyGroup.Equals && key.Label != "0").ToArray();
        // The cap binds in these windows: some key reaches it, none exceeds it.
        Assert.Contains(keys, key => Math.Abs(key.Bounds.Width * layout.Scale - SurfaceLayout.MaximumKeyWidth) <= Tolerance
            || Math.Abs(key.Bounds.Height * layout.Scale - SurfaceLayout.MaximumKeyHeight) <= Tolerance);
        double instrumentTop = Math.Min(layout.Navigation.Y, layout.Keys.Min(key => key.Bounds.Y));
        double instrumentBottom = layout.Keys.Max(key => key.Bounds.Bottom);
        if (layout.Posture == SurfacePosture.Landscape)
        {
            // A bounded instrument floats at the middle of its column.
            Near(instrumentTop, layout.Height - instrumentBottom);
            Near(layout.Height, layout.Page.Height);
        }
        else Near(instrumentTop, layout.Page.Bottom + (layout.Posture == SurfacePosture.Portrait ? 4 : 0));
    }

    [Fact]
    public void PortraitKeepsKeysInProportionAndGivesSpareRoomToThePage()
    {
        var narrow = SurfaceLayout.Compute(420, 780);
        var standard = SurfaceLayout.Compute(500, 780);
        Assert.True(narrow.Page.Height > standard.Page.Height);
        Near(narrow.Width, narrow.Page.Width);

        var wide = SurfaceLayout.Compute(1150, 900);
        Assert.Equal(SurfacePosture.Portrait, wide.Posture);
        double left = wide.Keys.Min(key => key.Bounds.X), right = wide.Keys.Max(key => key.Bounds.Right);
        Near(left, wide.Width - right);
        Assert.True(right - left < wide.Width - 2 * SurfaceLayout.Margin);
    }

    [Theory]
    [InlineData(500, 780)]
    [InlineData(1100, 950)]
    [InlineData(1400, 868)]
    [InlineData(480, 360)]
    public void FunctionAndTemplateFamiliesKeepTheirRowsAndColumnsWheneverAllAreShown(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        AssertGrid(layout, KeyGroup.Function, ScientificKeypad.Functions, 3);
        AssertGrid(layout, KeyGroup.Template, ScientificKeypad.Templates, 2);
    }

    [Theory]
    [InlineData(500, 780)]
    [InlineData(1400, 868)]
    [InlineData(360, 800)]
    public void DigitsKeepTheCalculatorOrderUnderTheConstants(double width, double height)
    {
        var keys = SurfaceLayout.Compute(width, height).Keys.ToDictionary(key => key.Label);
        string[][] rows = { new[] { "e", "π", "i" }, new[] { "7", "8", "9" }, new[] { "4", "5", "6" }, new[] { "1", "2", "3" } };
        for (int row = 0; row < rows.Length; row++)
            for (int column = 0; column < 3; column++)
            {
                var key = keys[rows[row][column]].Bounds;
                if (column > 0)
                {
                    Near(keys[rows[row][column - 1]].Bounds.Y, key.Y);
                    Near(keys[rows[row][column - 1]].Bounds.Right, key.X);
                }
                if (row > 0)
                {
                    Near(keys[rows[row - 1][column]].Bounds.X, key.X);
                    Near(keys[rows[row - 1][column]].Bounds.Bottom, key.Y);
                }
            }
        Assert.True(keys["0"].Bounds.Y >= keys["1"].Bounds.Bottom - Tolerance);
        Assert.True(keys["."].Bounds.X >= keys["0"].Bounds.Right - Tolerance);
    }

    [Theory]
    [InlineData(500, 780)]
    [InlineData(1400, 868)]
    [InlineData(360, 800)]
    public void EqualsSealsTheBottomRightCornerOfTheInstrument(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        var equals = layout.Keys.Single(key => key.Group == KeyGroup.Equals).Bounds;
        Near(layout.Keys.Max(key => key.Bounds.Right), equals.Right);
        Near(layout.Keys.Max(key => key.Bounds.Bottom), equals.Bottom);
        double digit = layout.Keys.Where(key => key.Label is "7" or "8" or "9").Max(key => key.Bounds.Width * key.Bounds.Height);
        Assert.True(equals.Width * equals.Height >= digit - Tolerance);
    }

    [Theory]
    [InlineData(500, 780)]
    [InlineData(1400, 868)]
    [InlineData(360, 800)]
    [InlineData(300, 360)]
    public void SymbolicModeAddsTheUnknownXBesideTheConstants(double width, double height)
    {
        var numeric = SurfaceLayout.Compute(width, height);
        var symbolic = SurfaceLayout.Compute(width, height, symbolic: true);
        Assert.DoesNotContain(numeric.Keys, key => key.Label == "x");
        Assert.True(symbolic.Symbolic);
        Assert.False(symbolic.HasSameKeys(numeric));
        // e π i x share the constant row and exactly the width of 7 8 9 beneath it.
        var row = symbolic.Keys.Where(key => key.Group == KeyGroup.Constant).OrderBy(key => key.Bounds.X).ToArray();
        Assert.Equal(new[] { "e", "π", "i", "x" }, row.Select(key => key.Label));
        var digits = symbolic.Keys.Where(key => key.Label is "7" or "9").OrderBy(key => key.Bounds.X).ToArray();
        Near(digits[0].Bounds.X, row[0].Bounds.X);
        Near(digits[1].Bounds.Right, row[3].Bounds.Right);
        foreach (var key in row)
        {
            Near(row[0].Bounds.Y, key.Bounds.Y);
            Near(row[0].Bounds.Width, key.Bounds.Width);
        }
        Assert.Equal(numeric.Keys.Count + 1, symbolic.Keys.Count);
    }

    [Fact]
    public void SlimWindowsUseAPhoneNumberPadWithAnOperatorColumn()
    {
        var layout = SurfaceLayout.Compute(360, 800);
        Assert.Equal(SurfacePosture.Slim, layout.Posture);
        var keys = layout.Keys.ToDictionary(key => key.Label);
        double right = layout.Keys.Max(key => key.Bounds.Right);
        string[] operators = { "÷", "×", "−", "+", "=" }, rows = { "e", "7", "4", "1", "," };
        for (int i = 0; i < operators.Length; i++)
        {
            Near(keys[rows[i]].Bounds.Y, keys[operators[i]].Bounds.Y);
            Near(right, keys[operators[i]].Bounds.Right);
        }
        Assert.Equal(new[] { "sin", "cos", "tan", "ln", "log", "abs", "n!", "nPr", "nCr" },
            layout.Keys.Where(key => key.Group == KeyGroup.Function).OrderBy(key => key.Index).Select(key => key.Label));
        // Percent and Ans remain in the categorized ƒ catalog at this width.
        Assert.DoesNotContain(layout.Keys, key => key.Label is "%" or "Ans");
        foreach (string label in new[] { "2nd", "ƒ", "DEL", "AC" }) Near(layout.Keys.Min(key => key.Bounds.Y), keys[label].Bounds.Y);
        Assert.True(layout.Navigation.Width >= layout.Keys.Max(key => key.Bounds.Right) - layout.Keys.Min(key => key.Bounds.X) - Tolerance);
    }

    [Fact]
    public void ResizingWithinAPostureKeepsTheSameKeysInTheSameOrder()
    {
        var standard = SurfaceLayout.Compute(500, 780).Keys.Select(key => (key.Group, key.Label, key.Index));
        var resized = SurfaceLayout.Compute(700, 900).Keys.Select(key => (key.Group, key.Label, key.Index));
        Assert.Equal(standard, resized);
        Assert.True(SurfaceLayout.Compute(1000, 620).HasSameKeys(SurfaceLayout.Compute(1728, 1021)));
        Assert.False(SurfaceLayout.Compute(500, 780).HasSameKeys(SurfaceLayout.Compute(1000, 620)));
    }

    [Fact]
    public void AnInputMethodCanKeepTheBuiltPostureWhileTheWindowCrossesABreakpoint()
    {
        var held = SurfaceLayout.Compute(1000, 620, SurfacePosture.Portrait);
        Assert.Equal(SurfacePosture.Portrait, held.Posture);
        Assert.True(held.HasSameKeys(SurfaceLayout.Compute(500, 780)));
        Near(SurfaceLayout.Compute(1000, 620).Scale, held.Scale);
        var slim = SurfaceLayout.Compute(1400, 868, SurfacePosture.Slim);
        Assert.True(slim.HasSameKeys(SurfaceLayout.Compute(360, 800)));
        Assert.All(slim.Keys, key => Assert.True(key.Bounds.Width > 0 && key.Bounds.Height > 0, key.Label));
    }

    [Theory]
    [InlineData(300, 360)]
    [InlineData(500, 780)]
    [InlineData(360, 800)]
    [InlineData(1728, 1021)]
    public void ChromeAndTypeNeverShrinkBelowTheirNativeSizes(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        // The toolbar is native size unless the page is narrower than the native
        // toolbar; then it fills the page width instead of overflowing it.
        double pagePoints = layout.Page.Width * layout.Scale;
        Near(38 * Math.Min(Math.Max(1, layout.Scale), pagePoints / SurfaceLayout.MinimumToolbarWidth), layout.ToolbarHeight * layout.Scale);
        Assert.True(layout.Page.Width / layout.ToolbarScale >= SurfaceLayout.MinimumToolbarWidth - Tolerance);
        if (pagePoints >= SurfaceLayout.MinimumToolbarWidth) Assert.True(layout.ToolbarHeight * layout.Scale >= 38 - Tolerance);
        Near(Math.Max(1, layout.Scale), layout.ChromeScale * layout.Scale);
        Near(Math.Clamp(Math.Sqrt(layout.Scale), 1, 1.4), layout.TypeScale * layout.Scale);
        // The editable formula stays readable on a small page.
        Assert.True(layout.FormulaScale * layout.Scale * 32 >= 18 - Tolerance);
        double header = layout.Keys.Single(key => key.Label == "2nd").Bounds.Height;
        Assert.True(header * layout.Scale >= 30 - Tolerance);
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(1.5)]
    [InlineData(2.0)]
    [InlineData(3.0)]
    public void PixelSnappedKeysStillMeetEdgeToEdge(double pixelsPerUnit)
    {
        foreach (var (width, height) in new[] { (300.0, 360.0), (500.0, 780.0), (900.0, 1000.0), (1000.0, 620.0), (1728.0, 1021.0), (360.0, 800.0), (2600.0, 1500.0) })
        {
            var layout = SurfaceLayout.Compute(width, height);
            var cells = layout.Keys.Select(key => key.Bounds.Snap(pixelsPerUnit)).ToArray();
            for (int i = 0; i < cells.Length; i++)
            {
                string name = $"{layout.Keys[i].Label} at {width}×{height}, {pixelsPerUnit}x";
                foreach (double edge in new[] { cells[i].X, cells[i].Y, cells[i].Right, cells[i].Bottom })
                    Near(Math.Round(edge * pixelsPerUnit), edge * pixelsPerUnit);
                Assert.True(cells[i].Width > 0 && cells[i].Height > 0, name);
                for (int j = i + 1; j < cells.Length; j++)
                {
                    LayoutRect a = layout.Keys[i].Bounds, b = layout.Keys[j].Bounds;
                    Assert.False(cells[i].Overlaps(cells[j]), $"{name} overlaps {layout.Keys[j].Label}");
                    // Layout rounding per element would move a shared edge twice.
                    if (Math.Abs(a.Right - b.X) <= Tolerance) Near(cells[i].Right, cells[j].X);
                    if (Math.Abs(b.Right - a.X) <= Tolerance) Near(cells[j].Right, cells[i].X);
                    if (Math.Abs(a.Bottom - b.Y) <= Tolerance) Near(cells[i].Bottom, cells[j].Y);
                    if (Math.Abs(b.Bottom - a.Y) <= Tolerance) Near(cells[j].Bottom, cells[i].Y);
                }
            }
        }
    }

    private static void AssertUsable(double windowWidth, double windowHeight, bool symbolic = false)
    {
        var layout = SurfaceLayout.Compute(windowWidth, windowHeight, symbolic: symbolic);
        string size = $"{windowWidth}×{windowHeight} ({layout.Posture})";
        var surface = new LayoutRect(0, 0, layout.Width, layout.Height);
        Assert.Equal(SurfaceLayout.Classify(windowWidth, windowHeight), layout.Posture);
        Assert.True(layout.Page.IsInside(surface), size);
        Assert.True(layout.Navigation.IsInside(surface), size);
        Assert.True(layout.Page.Width >= 320 - Tolerance, size);
        Assert.True(layout.Page.Height >= layout.ToolbarHeight + 100, size);
        Assert.False(layout.Page.Overlaps(layout.Navigation), size);
        Assert.True(layout.Navigation.Width * layout.Scale >= 80 && layout.Navigation.Height * layout.Scale >= 30, size);
        Assert.Equal(ExpectedLabels(layout.Posture, symbolic), layout.Keys.Select(key => key.Label).OrderBy(label => label, StringComparer.Ordinal));

        for (int i = 0; i < layout.Keys.Count; i++)
        {
            var key = layout.Keys[i];
            string name = $"{key.Label} at {size}";
            Assert.True(key.Bounds.IsInside(surface), name);
            Assert.False(key.Bounds.Overlaps(layout.Page), name);
            Assert.False(key.Bounds.Overlaps(layout.Navigation), name);
            // Points on screen, including the visual gap that belongs to the hit target.
            Assert.True(key.Bounds.Width * layout.Scale >= 24 && key.Bounds.Height * layout.Scale >= 20, name);
            if (key.Group != KeyGroup.Equals && key.Label != "0")
            {
                Assert.InRange(key.Bounds.Width / key.Bounds.Height, .55, 2.8);
                Assert.True(key.Bounds.Width * layout.Scale <= SurfaceLayout.MaximumKeyWidth + Tolerance
                    && key.Bounds.Height * layout.Scale <= SurfaceLayout.MaximumKeyHeight + Tolerance, name);
            }
            for (int j = i + 1; j < layout.Keys.Count; j++)
                Assert.False(key.Bounds.Overlaps(layout.Keys[j].Bounds), $"{name} overlaps {layout.Keys[j].Label}");
        }
    }

    private static string[] ExpectedLabels(SurfacePosture posture, bool symbolic = false)
    {
        var labels = new List<string>
        {
            "2nd", "ƒ", "DEL", "AC", "e", "π", "i", "(", ")", "group", "+", "−", "×", "÷", "=",
            "7", "8", "9", "4", "5", "6", "1", "2", "3", ",", "0", "."
        };
        if (symbolic) labels.Add("x");
        bool slim = posture == SurfacePosture.Slim;
        var functions = slim ? new[] { 0, 1, 2, 3, 4, 5, 9, 10, 11 } : Enumerable.Range(0, ScientificKeypad.Functions.Count).ToArray();
        labels.AddRange(functions.Select(index => ScientificKeypad.Functions[index].First.Operation));
        labels.AddRange(ScientificKeypad.Templates.Take(slim ? 4 : ScientificKeypad.Templates.Count).Select(pair => pair.First.Operation));
        return labels.OrderBy(label => label, StringComparer.Ordinal).ToArray();
    }

    private static void AssertGrid(SurfaceLayout layout, KeyGroup group, IReadOnlyList<ScientificKeyPair> catalog, int columns)
    {
        var keys = layout.Keys.Where(key => key.Group == group).OrderBy(key => key.Index).ToArray();
        Assert.Equal(catalog.Count, keys.Length);
        for (int i = 0; i < keys.Length; i++)
        {
            Assert.Equal(i, keys[i].Index);
            Assert.Equal(catalog[i].First.Operation, keys[i].Label);
            if (i % columns > 0)
            {
                Near(keys[i - 1].Bounds.Y, keys[i].Bounds.Y);
                Assert.True(keys[i].Bounds.X >= keys[i - 1].Bounds.Right - Tolerance);
            }
            if (i >= columns)
            {
                Near(keys[i - columns].Bounds.X, keys[i].Bounds.X);
                Assert.True(keys[i].Bounds.Y >= keys[i - columns].Bounds.Bottom - Tolerance);
            }
        }
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) <= Tolerance, $"Expected {expected}, actual {actual}");
}
