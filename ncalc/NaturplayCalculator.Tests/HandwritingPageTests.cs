#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Presentation.Animation;
using NaturplayCalculator.Presentation.Handwriting;
using Xunit;

namespace NaturplayCalculator.Tests;

// Handwriting on the calculator's page: what is written is read together with the formula
// that already stands there, and becomes the formula the keypad would have written.
public sealed class HandwritingInterpretationTests
{
    [Theory]
    [InlineData(@"\frac{1}{2}+3", "", "((1)/(2))+3", false)]
    [InlineData("12+38=", "", "12+38", true)]
    [InlineData(@"|1-5|\times 2", "", "Abs(1-5)*2", false)]
    [InlineData(@"\frac{3}{ \square}", "", "((3)/())", false)]
    [InlineData(@"\sqrt{}+2^3", "", "sqrt()+2^(3)", false)]
    [InlineData(@"9+\left(6\right)", "", "9+(6)", false)]
    // What was printed on the page and left alone is still there.
    [InlineData(@"12+38\times 7", "12+38", "12+38*7", false)]
    [InlineData(@"\frac{12+38}{7}", "12+38", "((12+38)/(7))", false)]
    public void WhatTheModelWroteBecomesTheStoredFormula(string latex, string printed, string source, bool evaluate)
    {
        Assert.True(HandwritingReader.TryInterpret(latex, printed, out string read, out bool equals));
        Assert.Equal((source, evaluate), (read, equals));
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("=", "")]
    [InlineData("1=2", "")]
    [InlineData(@"\frac{1}{2", "")]
    [InlineData("|2", "")]
    // A printed symbol that was not touched must not be lost or changed by a reading.
    [InlineData("12+8", "12+38")]
    [InlineData("12+39", "12+38")]
    public void AReadingTheCalculatorCannotUseIsRefused(string latex, string printed) =>
        Assert.False(HandwritingReader.TryInterpret(latex, printed, out _, out _));
}

public sealed class HandwritingLayoutTests
{
    private static TexRenderResult Layout(string source, double size = 32) =>
        new TexLayoutEngine().Render(ExpressionPreview.Create(source, true).Formula.Latex, size);

    [Fact]
    public void ThePrintedFormulaIsDrawnWithItsGlyphsRulesAndEmptyPlaces()
    {
        var picture = new InkPicture();
        var layout = Layout("((12)/())");
        TypesetInk.Add(picture, layout, 100, 50);
        // Two digits from the atlas, the bar, and a square in the empty denominator.
        Assert.Equal(2, picture.Masks.Count);
        Assert.Equal(2, picture.Strokes.Count);
        Assert.Contains(picture.Strokes, stroke => stroke.Points.Count == 5);
        Assert.All(picture.Masks, mask => Assert.True(mask.Place.Left >= 100 && mask.Place.Top >= 50));
        // Left out when asked: an erased glyph, a place that is being written into.
        var partial = new InkPicture();
        TypesetInk.Add(partial, layout, 0, 0, 1, command => command.Text != "2", _ => false);
        Assert.Single(partial.Masks);
        Assert.Single(partial.Strokes);
    }

    [Fact]
    public void TheAtlasHasTheGlyphsOfAFormula()
    {
        foreach (char character in "0123456789+−×÷⋅.,()!%πei=|") Assert.True(GlyphAtlas.Default.TryGet(character, false, out _), character.ToString());
        Assert.True(GlyphAtlas.Default.TryGet('x', true, out var italic));
        Assert.Contains(italic.Mask.Coverage, value => value > 200);
        Assert.False(GlyphAtlas.Default.TryGet('中', false, out _));
    }

    [Fact]
    public void TheFormulaIsSetWhereItWasWrittenAndAsLargeAsItWasWritten()
    {
        var layout = Layout("12+38");
        var box = HandwritingPlacement.InkBox(layout);
        // Written 80 units tall, from (100, 60).
        var placed = HandwritingPlacement.Place(layout, 32, new InkBounds(100, 60, 300, 140), 472, 272);
        double scale = placed.FontSize / 32;
        Assert.Equal(80 / box.Height, scale, 6);
        Assert.Equal(100, placed.X + box.Left * scale, 6);
        Assert.Equal(100, placed.Y + (box.Top + box.Height / 2) * scale, 6);
        // A formula too large for the paper that shows is set no larger than fits it. It stays
        // where it was written all the same: bringing it into sight is left to the view.
        var fitted = HandwritingPlacement.Place(Layout("123456789+123456789+123456789"), 32, new InkBounds(300, 200, 480, 290), 472, 272);
        var wide = HandwritingPlacement.InkBox(Layout("123456789+123456789+123456789"));
        double small = fitted.FontSize / 32;
        Assert.Equal(472, wide.Width * small, 6);
        Assert.Equal(300, fitted.X + wide.Left * small, 6);
        Assert.Equal(245, fitted.Y + (wide.Top + wide.Height / 2) * small, 6);
        // Where the writer looks closely at a part, the paper that shows sets no limit.
        var free = HandwritingPlacement.Place(Layout("123456789+123456789+123456789"), 32, new InkBounds(300, 200, 480, 290));
        Assert.Equal(90 / wide.Height, free.FontSize / 32, 6);
    }

    [Fact]
    public void StrokesTurnIntoTheSymbolsNearestToThem()
    {
        var before = FormulaFrame.FromLayout(Layout("12"));
        var after = FormulaFrame.FromLayout(Layout("12+7"));
        var plus = after.Drawing.Single(d => d.Text == "+"); var seven = after.Drawing.Single(d => d.Text == "7");
        // Written larger than print, to the right of the old formula.
        InkStroke Over(FormulaDrawing d, double grow) => new(new[] { new InkPoint(d.Bounds.X - grow, d.Bounds.Y - grow), new InkPoint(d.Bounds.Right + grow, d.Bounds.Bottom + grow) }, 3);
        var ink = new[] { Over(plus, 6), Over(seven, 9) };
        var morph = InkMorph.Create(before, after, ink);
        Assert.True(morph.CanAnimate);
        Assert.Equal(InkMorph.DurationMilliseconds, morph.Duration);
        var start = morph.At(0);
        // At first the strokes are whole and the new symbols invisible, spread over their strokes.
        Assert.Equal(2, start.Drawing.Count(d => d.Text == InkMorph.InkText && d.Opacity > .99));
        var born = start.Drawing.Single(d => d.Text == "7");
        Assert.Equal(0, born.Opacity, 6);
        Assert.Equal(seven.Bounds.Width + 18 + 3, born.Bounds.Width, 6);
        // The symbols that were there stay visible throughout.
        Assert.All(new[] { 0, .5, 1 }, t => Assert.Equal(2, morph.At(t).Drawing.Count(d => (d.Text == "1" || d.Text == "2") && d.Opacity > .99)));
        // Halfway each stroke has moved towards its symbol and faded.
        var half = morph.At(.5).Drawing.Where(d => d.Text == InkMorph.InkText).ToList();
        Assert.All(half, d => Assert.InRange(d.Opacity, .01, .99));
        Assert.Same(after, morph.At(1));
        // Without a formula before and without new symbols, the strokes simply fade.
        var fading = InkMorph.Create(null, new FormulaFrame(10, 10, Array.Empty<FormulaDrawing>()), ink);
        Assert.All(fading.Pairs, pair => Assert.Equal((1d, 0d), (pair.From.Opacity, pair.To.Opacity)));
    }
}

public sealed class HandwritingReaderTests : IClassFixture<RecognizerFixture>
{
    private readonly RecognizerFixture fixture;
    public HandwritingReaderTests(RecognizerFixture fixture) { this.fixture = fixture; }

    private HandwritingReading Read(string source, Func<TexRenderResult?, IEnumerable<InkStroke>> write, double size = 60)
    {
        var layout = source.Length == 0 ? null : new TexLayoutEngine().Render(ExpressionPreview.Create(source, true).Formula.Latex, size);
        return HandwritingReader.Read(new HandwritingPage { Layout = layout, OriginX = 40, OriginY = 30 }, write(layout).ToList(),
            (picture, request) => fixture.Recognizer.Recognize(picture, request));
    }

    private static InkStroke Line(params (double X, double Y)[] points) => new(points.Select(p => new InkPoint(p.X, p.Y)).ToArray(), 3);
    // Symbols of straight strokes, as tall as the print beside them, from a left edge and a top.
    private static IEnumerable<InkStroke> Seven(double x, double y, double h) { yield return Line((x, y), (x + .55 * h, y), (x + .2 * h, y + h)); }
    private static IEnumerable<InkStroke> Plus(double x, double y, double h)
    { yield return Line((x, y + .5 * h), (x + .5 * h, y + .5 * h)); yield return Line((x + .25 * h, y + .25 * h), (x + .25 * h, y + .75 * h)); }
    private static IEnumerable<InkStroke> Four(double x, double y, double h)
    { yield return Line((x + .42 * h, y), (x, y + .66 * h), (x + .66 * h, y + .66 * h)); yield return Line((x + .46 * h, y + .22 * h), (x + .46 * h, y + h)); }
    private static InkBounds On(TexRect r) => new(40 + r.X, 30 + r.Y, 40 + r.Right, 30 + r.Bottom);
    private static InkBounds Digits(TexRenderResult layout) => layout.Commands.Where(c => c.Kind == TexDrawKind.Glyph).Select(c => On(c.Bounds)).Aggregate((a, b) => a.Union(b));

    [ModelFact]
    public void AFreshPageIsReadAsItIsWritten()
    {
        var reading = Read("", _ => Seven(0, 0, 60).Concat(Plus(50, 0, 60)).Concat(Four(96, 0, 60)));
        Assert.True(reading.Success);
        Assert.Equal("7+4", reading.Source);
        Assert.Equal(5, reading.Ink.Count);
    }

    [ModelFact]
    public void WritingBesideThePrintedFormulaContinuesIt()
    {
        var reading = Read("12+38", layout =>
        {
            var box = Digits(layout!); double h = box.Height * .7, y = box.Top + box.Height * .15;
            return Plus(box.Right + 10, y, h).Concat(Seven(box.Right + 20 + h * .5, y, h));
        });
        Assert.True(reading.Success);
        Assert.Equal("12+38+7", reading.Source);
        Assert.Empty(reading.Erased);
    }

    [ModelFact]
    public void WritingIntoAnEmptyPlaceFillsIt()
    {
        var reading = Read("((1)/())", layout =>
        {
            var slot = On(layout!.Regions.Single(r => r.IsEmptySlot).Bounds);
            return Seven(slot.CenterX - slot.Height * .25, slot.Top + slot.Height * .1, slot.Height * .8);
        });
        Assert.True(reading.Success);
        Assert.Equal("((1)/(7))", reading.Source);
    }

    [ModelFact]
    public void ALineThroughAPrintedSymbolCrossesItOut()
    {
        var reading = Read("12+38", layout =>
        {
            var eight = On(layout!.Commands.Single(c => c.Text == "8").Bounds);
            return new[] { Line((eight.Left - 3, eight.CenterY), (eight.Right + 3, eight.CenterY + 1)) };
        });
        Assert.True(reading.Success);
        Assert.Equal("12+3", reading.Source);
        Assert.Equal("8", Assert.Single(reading.Erased).Text);
        Assert.Empty(reading.Ink);
    }

    [ModelFact]
    public void AFractionWrittenHalfwayKeepsAnEmptyPlace()
    {
        var reading = Read("", _ => Seven(18, 0, 60).Append(Line((0, 76), (70, 77))));
        Assert.True(reading.Success);
        Assert.Equal("((7)/())", reading.Source);
    }

    [ModelFact]
    public void ThePrintedFormulaAloneReadsAsItself()
    {
        foreach (string source in new[] { "12+38*7", "((1)/(2))+sqrt(3)", "sin(30)^(2)", "2 π" })
        {
            var reading = Read(source, _ => Array.Empty<InkStroke>(), 44);
            Assert.True(reading.Success, source);
            Assert.Equal(ExpressionPreview.ToTex(source), ExpressionPreview.ToTex(reading.Source));
        }
    }
}
