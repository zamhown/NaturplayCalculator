using System;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;
using NaturplayCalculator.Presentation.Layout;
using Xunit;

namespace NaturplayCalculator.Tests;

// Both hosts draw the commands built here: macOS through Skia, Windows through XAML.
public sealed class FormulaPaintTests
{
    private const double Tolerance = 1e-6;
    private static readonly PaintColor Ink = new(220, 10, 20, 30), Insertion = new(255, 0, 120, 215),
        Slot = new(40, 0, 0, 0), Inactive = new(130, 90, 90, 90), Selection = new(90, 100, 160, 255);
    private static readonly FormulaPalette Palette = new(Ink, Insertion, Slot, Inactive, Selection);

    private sealed class Metrics : ITexFontMetrics
    {
        public TexGlyphMetrics Measure(string text, double size, TexFont font) =>
            new TexGlyphMetrics(text.Length * .55 * size, .65 * size, text.Contains('g') ? .22 * size : 0);
    }

    private static TexRenderResult Layout(string latex) => new TexLayoutEngine(new Metrics()).Render(latex, 24);
    private static FormulaFrame Frame(string latex) => FormulaFrame.FromLayout(Layout(latex));

    [Theory]
    [InlineData(1.0, 0.0, 0.0, 3.0, 3.0)]
    [InlineData(1.75, 10.3, 4.6, 2.2, 1.4)]
    [InlineData(2.5, 101.9, 47.1, 5.0, 3.0)]
    public void PlaceholdersAreOneSolidBlockOnWholeDevicePixels(double scale, double originX, double originY, double offsetX, double offsetY)
    {
        var frame = Frame(@"\square");
        var box = frame.Drawing.Single(d => d.Text == "□");
        var command = Assert.Single(FormulaPaint.Build(frame, Palette, Array.Empty<TexRect>(), null, null, new DeviceGrid(scale, originX, originY), offsetX, offsetY));
        // A filled block in the slot color: never an outlined frame of separate bars.
        Assert.Equal((PaintKind.RoundedRect, Slot, FormulaPaint.SlotRadius), (command.Kind, command.Color, command.Radius));
        var block = Assert.Single(command.Rects);
        foreach (double edge in new[] { originX + (block.X + offsetX) * scale, originX + (block.Right + offsetX) * scale,
            originY + (block.Y + offsetY) * scale, originY + (block.Bottom + offsetY) * scale })
            Assert.Equal(Math.Round(edge), edge, 6);
        // The near edges move by at most half a device pixel. The size is rounded as a whole, so
        // equal blocks stay equal; the far edges therefore move by at most one pixel.
        double half = box.Thickness / 2;
        Assert.True(Math.Abs(block.X - (box.Points.Min(p => p.X) - half)) * scale <= .5 + Tolerance);
        Assert.True(Math.Abs(block.Right - (box.Points.Max(p => p.X) + half)) * scale <= 1 + Tolerance);
        Assert.True(Math.Abs(block.Y - (box.Points.Min(p => p.Y) - half)) * scale <= .5 + Tolerance);
        Assert.True(Math.Abs(block.Bottom - (box.Points.Max(p => p.Y) + half)) * scale <= 1 + Tolerance);
        Assert.True(block.Width * scale >= 1 - Tolerance && block.Height * scale >= 1 - Tolerance);
    }

    [Fact]
    public void WithoutAGridAPlaceholderBlockFillsItsCell()
    {
        var frame = Frame(@"\square");
        var box = frame.Drawing.Single(d => d.Text == "□");
        var block = Assert.Single(FormulaPaint.Build(frame, Palette, Array.Empty<TexRect>(), null, null, null, 3, 3)).Rects.Single();
        double half = box.Thickness / 2;
        Assert.Equal(box.Points.Min(p => p.X) - half, block.X, 6);
        Assert.Equal(box.Points.Max(p => p.X) + half, block.Right, 6);
        Assert.Equal(box.Points.Min(p => p.Y) - half, block.Y, 6);
        Assert.Equal(box.Points.Max(p => p.Y) + half, block.Bottom, 6);
        // The block is centred on the math axis, a quarter of the type size above the baseline.
        Assert.Equal(box.Baseline - 24 * .25, (block.Y + block.Bottom) / 2, 6);
    }

    [Fact]
    public void EmptySlotsAndPlaceholdersAreTheSameSolidBlock()
    {
        var commands = FormulaPaint.Build(Frame(@"\frac{\phantom{0}}{\square}"), Palette, Array.Empty<TexRect>(), null, null, null, 3, 3);
        var blocks = commands.Where(c => c.Kind == PaintKind.RoundedRect).ToArray();
        Assert.Equal(2, blocks.Length);
        Assert.All(blocks, block => Assert.Equal((Slot, FormulaPaint.SlotRadius), (block.Color, block.Radius)));
        // Only the fraction bar remains a plain rule.
        Assert.Single(commands, c => c.Kind == PaintKind.Rect);
    }

    [Fact]
    public void EmptySlotsAreRoundedWithTheSlotColorAndGlyphsUseTheInk()
    {
        var frame = Frame(@"\frac{\phantom{0}}{2}");
        var commands = FormulaPaint.Build(frame, Palette, Array.Empty<TexRect>(), null, null, null, 3, 3);
        var slot = Assert.Single(commands, c => c.Kind == PaintKind.RoundedRect);
        Assert.Equal((Slot, FormulaPaint.SlotRadius), (slot.Color, slot.Radius));
        Assert.Equal(frame.Drawing.Single(d => d.IsSlot).Bounds, slot.Rects.Single());
        var digit = Assert.Single(commands, c => c.Kind == PaintKind.Glyph);
        Assert.Equal(("2", Ink), (digit.Drawing!.Text, digit.Color));
        // The fraction bar keeps its layout bounds when no device grid is requested.
        var rule = Assert.Single(commands, c => c.Kind == PaintKind.Rect);
        Assert.Equal(frame.Drawing.Single(d => d.Kind == TexDrawKind.Rule && !d.IsSlot).Bounds, rule.Rects.Single());
    }

    [Theory]
    [InlineData(1.0, 0.3, 0.6)]
    [InlineData(1.5, 7.25, 2.75)]
    [InlineData(3.0, 1.1, 9.9)]
    public void RulesLandOnWholeDevicePixelsOnlyWhenAGridIsSupplied(double scale, double originX, double originY)
    {
        var frame = Frame(@"\frac{1}{2}");
        var rule = frame.Drawing.Single(d => d.Kind == TexDrawKind.Rule);
        var bar = FormulaPaint.Build(frame, Palette, Array.Empty<TexRect>(), null, null, new DeviceGrid(scale, originX, originY), 2, 2)
            .Single(c => c.Kind == PaintKind.Rect).Rects.Single();
        foreach (double edge in new[] { originY + (bar.Y + 2) * scale, originY + (bar.Bottom + 2) * scale, originX + (bar.X + 2) * scale })
            Assert.Equal(Math.Round(edge), edge, 6);
        Assert.True(bar.Height * scale >= 1 - Tolerance);
        Assert.True(Math.Abs(bar.Y - rule.Bounds.Y) * scale <= .5 + Tolerance);
    }

    [Fact]
    public void AnActiveScopeKeepsItsInkAndDimsTheRestOfTheFormula()
    {
        var layout = Layout("1+2");
        var two = layout.Commands.Single(c => c.Text == "2");
        var commands = FormulaPaint.Build(FormulaFrame.FromLayout(layout), Palette, Array.Empty<TexRect>(), two.Span, null, null, 3, 3);
        Assert.Equal(Ink, commands.Single(c => c.Drawing?.Text == "2").Color);
        Assert.Equal(Inactive, commands.Single(c => c.Drawing?.Text == "1").Color);
        Assert.All(commands.Where(c => c.Drawing?.Text != "2"), c => Assert.Equal(Inactive, c.Color));
    }

    [Fact]
    public void OpacityScalesTheAlphaAndInvisibleOrDegenerateDrawingsAreSkipped()
    {
        var bounds = new TexRect(0, 0, 10, 10);
        FormulaDrawing Drawing(TexDrawKind kind, double opacity, int points) => new(kind, kind == TexDrawKind.Glyph ? "x" : "", TexFont.Roman, 20,
            bounds, 0, 10, 1, Enumerable.Range(0, points).Select(i => new TexPoint(i, i)).ToArray(), Opacity: opacity);
        var frame = new FormulaFrame(10, 10, new[]
        {
            Drawing(TexDrawKind.Glyph, .5, 0), Drawing(TexDrawKind.Glyph, .001, 0),
            Drawing(TexDrawKind.Polyline, 1, 1), Drawing(TexDrawKind.CubicCurve, 1, 4)
        });
        var commands = FormulaPaint.Build(frame, Palette, Array.Empty<TexRect>(), null, null, null, 3, 3);
        Assert.Equal(new[] { PaintKind.Glyph, PaintKind.Stroke }, commands.Select(c => c.Kind));
        Assert.Equal(Ink with { A = 110 }, commands[0].Color);
        Assert.Equal(TexDrawKind.CubicCurve, commands[1].Drawing!.Kind);
        Assert.Equal(1, commands[1].Thickness);
    }

    [Fact]
    public void SelectionIsOneInflatedRegionBeneathTheInkAndTheCaretIsDrawnLast()
    {
        var layout = Layout("12");
        var selected = layout.SelectionBounds(new TexSpan(0, layout.Commands.Max(c => c.Span.End)));
        var caret = layout.CaretAt(0);
        var commands = FormulaPaint.Build(FormulaFrame.FromLayout(layout), Palette, selected, null, caret, null, 3, 3);
        var region = commands[0];
        Assert.Equal((PaintKind.Region, Selection), (region.Kind, region.Color));
        Assert.Equal(selected.Count, region.Rects.Count);
        for (int i = 0; i < selected.Count; i++)
        {
            Assert.Equal(selected[i].X - FormulaPaint.SelectionInflateX, region.Rects[i].X, 6);
            Assert.Equal(selected[i].Width + 2 * FormulaPaint.SelectionInflateX, region.Rects[i].Width, 6);
            Assert.Equal(selected[i].Y - FormulaPaint.SelectionInflateY, region.Rects[i].Y, 6);
            Assert.Equal(selected[i].Height + 2 * FormulaPaint.SelectionInflateY, region.Rects[i].Height, 6);
        }
        var line = commands[^1];
        Assert.Equal((PaintKind.Line, Insertion, FormulaPaint.CaretThickness), (line.Kind, line.Color, line.Thickness));
        Assert.Equal((caret.X, caret.Top, caret.X, caret.Top + caret.Height), (line.From.X, line.From.Y, line.To.X, line.To.Y));
        Assert.DoesNotContain(FormulaPaint.Build(FormulaFrame.FromLayout(layout), Palette, Array.Empty<TexRect>(), null, null, null, 3, 3),
            c => c.Kind is PaintKind.Region or PaintKind.Line);
    }

    [Theory]
    [InlineData(@"\operatorname{sin}")]
    [InlineData("x")]
    [InlineData(@"\square")]
    public void WordFacesSpanOneTypographicBandAroundTheirBaseline(string latex)
    {
        var layout = Layout(latex);
        Assert.True(FormulaInk.IsWord(layout));
        var first = layout.Commands[0];
        var (_, top, _, bottom) = FormulaInk.Box(layout);
        Assert.Equal(Math.Min(layout.Commands.Min(c => c.Points.Count == 0 ? c.Bounds.Y : c.Points.Min(p => p.Y) - c.Thickness / 2),
            first.Baseline - .85 * first.FontSize), top, 6);
        Assert.Equal(first.Baseline + .35 * first.FontSize, bottom, 6);
    }

    [Theory]
    [InlineData(@"\frac{1}{2}")]
    [InlineData(@"\sqrt{2}")]
    [InlineData(@"\frac{\phantom{0}}{2}")]
    public void StructuredFacesAreBoundedByTheirOwnStrokes(string latex)
    {
        var layout = Layout(latex);
        Assert.False(FormulaInk.IsWord(layout));
        var (left, top, right, bottom) = FormulaInk.Box(layout);
        var ink = layout.Commands.Select(c => c.Points.Count == 0 ? (c.Bounds.X, c.Bounds.Y, c.Bounds.Right, c.Bounds.Bottom)
            : (c.Points.Min(p => p.X) - c.Thickness / 2, c.Points.Min(p => p.Y) - c.Thickness / 2,
                c.Points.Max(p => p.X) + c.Thickness / 2, c.Points.Max(p => p.Y) + c.Thickness / 2)).ToArray();
        Assert.Equal((ink.Min(i => i.Item1), ink.Min(i => i.Item2), ink.Max(i => i.Item3), ink.Max(i => i.Item4)), (left, top, right, bottom));
    }

    [Theory]
    [InlineData("sin", true)][InlineData("Ans", true)][InlineData("nPr", true)][InlineData("10", true)]
    [InlineData("−1", true)][InlineData("%", true)][InlineData("!", true)]
    [InlineData("π", false)][InlineData("σ", false)][InlineData("⋯", false)][InlineData("□", false)]
    [InlineData("(", false)][InlineData("中", false)][InlineData("", false)]
    public void KeyLabelsAreWordsDigitsAndTheSignsEveryInterfaceFontCarries(string text, bool label) =>
        Assert.Equal(label, FormulaInk.IsLabelText(text));
}
