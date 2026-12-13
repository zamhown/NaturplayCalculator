#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Presentation.Handwriting;
using Xunit;

namespace NaturplayCalculator.Tests;

// What the shapes and the places of the marks tell about a formula, apart from what the
// model reads in the picture: a sign is only read where some mark could be that sign, and a
// small symbol raised beside another is a superscript.
public sealed class InkEvidenceTests
{
    private static InkStroke Line(params (double X, double Y)[] points) => new(points.Select(p => new InkPoint(p.X, p.Y)).ToArray(), 3);
    private static IEnumerable<InkStroke> Seven(double x, double y = 0, double h = 60) { yield return Line((x, y), (x + .55 * h, y), (x + .2 * h, y + h)); }
    private static IEnumerable<InkStroke> Four(double x, double y = 0, double h = 60)
    { yield return Line((x + .42 * h, y), (x, y + .66 * h), (x + .66 * h, y + .66 * h)); yield return Line((x + .46 * h, y + .22 * h), (x + .46 * h, y + h)); }
    private static InkStroke Dot(double x, double y) => Line((x, y), (x + .8, y + .6));
    private static IEnumerable<InkStroke> One(InkStroke stroke) { yield return stroke; }
    private static InkPicture Page(params IEnumerable<InkStroke>[] symbols)
    {
        var picture = new InkPicture();
        foreach (var stroke in symbols.SelectMany(s => s)) picture.Add(stroke);
        return picture;
    }

    [Fact]
    public void ADecimalPointNeedsADot()
    {
        Assert.Contains('.', InkEvidence.Unwritten(Page(Seven(0), Four(50))));
        Assert.DoesNotContain('.', InkEvidence.Unwritten(Page(Seven(0), One(Dot(42, 58)), Four(50))));
    }

    [Fact]
    public void ASlashNeedsASlantedLine()
    {
        // An upright one between two digits is not a slash.
        Assert.Contains('/', InkEvidence.Unwritten(Page(Seven(0), One(Line((48, 0), (46, 60))), Four(60))));
        Assert.DoesNotContain('/', InkEvidence.Unwritten(Page(Seven(0), One(Line((70, 0), (44, 62))), Four(80))));
        // A line slanted the other way is not one either.
        Assert.Contains('/', InkEvidence.Unwritten(Page(Seven(0), One(Line((44, 0), (70, 62))), Four(80))));
    }

    [Fact]
    public void AnEqualsSignNeedsTwoBarsOfALength()
    {
        Assert.Contains('=', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 30), (80, 30))))));
        Assert.DoesNotContain('=', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 24), (80, 24))), One(Line((50, 38), (81, 38))))));
        // A minus sign beside a fraction bar is not an equals sign.
        Assert.Contains('=', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 30), (80, 30))), One(Line((95, 31), (260, 31))), Four(150, -70), Four(150, 44))));
    }

    [Fact]
    public void AFactorialNeedsADotUnderAnUprightLine()
    {
        Assert.Contains('!', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 0), (50, 60))))));
        Assert.DoesNotContain('!', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 0), (50, 44))), One(Dot(50, 58)))));
        // A decimal point after a one is not under it.
        Assert.Contains('!', InkEvidence.Unwritten(Page(One(Line((50, 0), (50, 60))), One(Dot(72, 58)), Four(84))));
    }

    [Fact]
    public void ADivisionSignNeedsABarBetweenTwoDots()
    {
        Assert.Contains('÷', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 30), (80, 30))), Four(96))));
        Assert.DoesNotContain('÷', InkEvidence.Unwritten(Page(Seven(0), One(Line((50, 30), (80, 30))), One(Dot(65, 16)), One(Dot(65, 44)), Four(96))));
    }

    [Fact]
    public void BarsOfAnAbsoluteValueNeedTwoUprightLines()
    {
        Assert.Contains('|', InkEvidence.Unwritten(Page(One(Line((0, -6), (0, 66))), Seven(12))));
        Assert.DoesNotContain('|', InkEvidence.Unwritten(Page(One(Line((0, -6), (0, 66))), Seven(12), One(Line((58, -6), (58, 66))))));
    }

    [Fact]
    public void APrintedLineHasTheShapeOfItsInk()
    {
        // Coverage of a thin line from the lower left to the upper right, and of an upright one.
        var slanted = new byte[40 * 40]; var upright = new byte[40 * 40];
        for (int i = 0; i < 40; i++)
        {
            slanted[(39 - i) * 40 + i] = 255; if (i > 0) slanted[(39 - i) * 40 + i - 1] = 255;
            upright[i * 40 + 20] = upright[i * 40 + 21] = 255;
        }
        InkPicture With(byte[] coverage)
        {
            var picture = Page(Seven(0), Four(120));
            picture.Add(new InkMask(coverage, 40, 40), new InkBounds(52, 0, 112, 60));
            return picture;
        }
        Assert.DoesNotContain('/', InkEvidence.Unwritten(With(slanted)));
        Assert.Contains('/', InkEvidence.Unwritten(With(upright)));
    }

    [Fact]
    public void ASmallSymbolRaisedBesideAnotherIsASuperscript()
    {
        Assert.Equal(0, InkEvidence.Raised(Page(Seven(0), Four(50))));
        Assert.Equal(1, InkEvidence.Raised(Page(Seven(0), Four(40, -14, 30))));
        // Two digits of one exponent are one superscript; a second base has its own.
        Assert.Equal(1, InkEvidence.Raised(Page(Seven(0), Four(40, -14, 30), Seven(64, -14, 30))));
        Assert.Equal(2, InkEvidence.Raised(Page(Seven(0), Four(40, -14, 30), Seven(80), Four(120, -14, 30))));
        // A sign after a digit stands lower and is no superscript; nor is a digit written a little smaller.
        Assert.Equal(0, InkEvidence.Raised(Page(Seven(0), One(Line((44, 30), (70, 30))), One(Line((57, 17), (57, 43))), Four(80, 6, 52))));
    }

    [Fact]
    public void WhatStandsOverAFractionBarIsNotRaised()
    {
        // A seven and then a smaller fraction: its numerator stands high, but over its bar.
        var picture = Page(Seven(0), Four(52, -18, 34), One(Line((46, 24), (84, 24))), Seven(54, 32, 34));
        Assert.Equal(0, InkEvidence.Raised(picture));
    }

    [Fact]
    public void OnlyWhatWasWrittenCounts()
    {
        var picture = Page(Seven(0), Four(40, -14, 30));
        // The strokes from the third on are new: nothing of the raised four is.
        Assert.Equal(0, InkEvidence.Raised(picture, firstStroke: 3));
        Assert.Equal(1, InkEvidence.Raised(picture, firstStroke: 1));
    }
}

public sealed class HandwritingReaderEvidenceTests
{
    private static InkStroke Line(params (double X, double Y)[] points) => new(points.Select(p => new InkPoint(p.X, p.Y)).ToArray(), 3);
    private static TexRenderResult Print(string source) => new TexLayoutEngine().Render(ExpressionPreview.Create(source, true).Formula.Latex, 60);

    // A recognizer that writes what it is told to, and keeps what it was asked.
    private static HandwritingReader.Recognizer Writes(Action<RecognitionRequest> asked, params string[] latex) => (_, request) =>
    {
        asked(request);
        var usable = latex.Where(reading => request.Accept!(reading)).ToList();
        var candidates = usable.Concat(latex.Except(usable)).Select((reading, i) => new RecognitionCandidate(reading, 1.0 / (i + 1))).ToList();
        return new RecognitionResult(candidates, usable.Count > 0, 1, 1);
    };

    [Fact]
    public void TheOtherReadingsAreGivenAsFormulas()
    {
        var strokes = new[] { Line((0, 0), (30, 0), (10, 60)) };
        var reading = HandwritingReader.Read(new HandwritingPage(), strokes, Writes(_ => { }, "7+4", "7+9", @"7+\alpha", "7 + 4", "7+4^{2}"), also: 2);
        Assert.True(reading.Success);
        Assert.Equal("7+4", reading.Source);
        // Without what the calculator cannot read, and without the same formula written otherwise.
        Assert.Equal(new[] { "7+9", "7+4^(2)" }, reading.Alternatives);
    }

    [Fact]
    public void OtherReadingsAreAskedForOnlyOnRequest()
    {
        var strokes = new[] { Line((0, 0), (30, 0), (10, 60)) };
        RecognitionRequest? asked = null;
        HandwritingReader.Read(new HandwritingPage(), strokes, Writes(request => asked = request, "7"));
        Assert.Equal(0, asked!.Also);
        HandwritingReader.Read(new HandwritingPage(), strokes, Writes(request => asked = request, "7"), also: 2);
        Assert.Equal(2, asked!.Also);
    }

    [Fact]
    public void ASignIsOnlyReadWhereAMarkCouldBeIt()
    {
        RecognitionRequest? asked = null;
        var seven = Line((0, 0), (30, 0), (10, 60));
        HandwritingReader.Read(new HandwritingPage(), new[] { seven }, Writes(request => asked = request, "7"));
        foreach (char sign in "/|!.=÷") Assert.Contains(sign, asked!.Forbidden);
        HandwritingReader.Read(new HandwritingPage(), new[] { seven, Line((40, 58), (40.8, 58.6)) }, Writes(request => asked = request, "7"));
        Assert.DoesNotContain('.', asked!.Forbidden);
        // What is printed on the page may be read, whatever its glyphs look like.
        var layout = Print("3.5!");
        HandwritingReader.Read(new HandwritingPage { Layout = layout }, new[] { Line((400, 0), (430, 0), (410, 60)) }, Writes(request => asked = request, "3.5!7"));
        Assert.DoesNotContain('.', asked!.Forbidden);
        Assert.DoesNotContain('!', asked.Forbidden);
        Assert.Contains('=', asked.Forbidden);
    }

    [Fact]
    public void TheSuperscriptsOfThePageAreExpectedInTheReading()
    {
        RecognitionRequest? asked = null;
        var layout = Print("2^(3)+7");
        var box = HandwritingPlacement.InkBox(layout);
        // A seven as tall as the print is written beside the formula, which has one superscript.
        HandwritingReader.Read(new HandwritingPage { Layout = layout },
            new[] { Line((box.Right + 10, box.Top + 8), (box.Right + 34, box.Top + 8), (box.Right + 18, box.Bottom)) },
            Writes(request => asked = request, "2^{3}+77"));
        Assert.Equal(1, asked!.Superscripts);
        // A small seven raised beside the last printed digit is one more.
        var print = new InkPicture();
        TypesetInk.Add(print, layout, 0, 0);
        var seven = print.Masks[^1].Place;
        double h = seven.Height * .5, top = seven.Top - h * .4;
        HandwritingReader.Read(new HandwritingPage { Layout = layout },
            new[] { Line((seven.Right + 4, top), (seven.Right + 4 + h * .55, top), (seven.Right + 4 + h * .2, top + h)) },
            Writes(request => asked = request, "2^{3}+7^{7}"));
        Assert.Equal(2, asked!.Superscripts);
        // A printed superscript that is crossed out is no longer expected.
        var three = layout.Commands.Single(c => c.Text == "3").Bounds;
        HandwritingReader.Read(new HandwritingPage { Layout = layout },
            new[] { Line((three.X - 2, three.Y + three.Height / 2), (three.Right + 2, three.Y + three.Height / 2 + .5)) },
            Writes(request => asked = request, "2+7"));
        Assert.Equal(0, asked!.Superscripts);
    }

    [Fact]
    public void APageWhosePrintCannotBeWrittenIsNotGivenToTheModel()
    {
        var layout = Print("5 nPr 3");
        var box = HandwritingPlacement.InkBox(layout);
        var seven = Line((box.Right + 20, box.Top), (box.Right + 50, box.Top), (box.Right + 30, box.Bottom));
        bool asked = false;
        var reading = HandwritingReader.Read(new HandwritingPage { Layout = layout }, new[] { seven }, Writes(_ => asked = true, "7"));
        Assert.False(asked);
        Assert.False(reading.Success);
        Assert.True(reading.Unwritable);
        Assert.Single(reading.Ink);
        var misread = HandwritingReader.Read(new HandwritingPage { Layout = Print("12+38") }, new[] { Line((400, 0), (430, 0), (410, 60)) }, Writes(_ => { }, "12+39"));
        Assert.False(misread.Success);
        Assert.False(misread.Unwritable);
    }

    [Fact]
    public void OnceSuchPrintIsCrossedOutThePageIsReadAgain()
    {
        var layout = Print("5 nPr 3");
        InkStroke Through(string symbol)
        {
            var glyph = layout.Commands.Single(c => c.Text == symbol).Bounds;
            return Line((glyph.X - 2, glyph.Y + glyph.Height / 2), (glyph.Right + 2, glyph.Y + glyph.Height / 2 + .5));
        }
        var box = HandwritingPlacement.InkBox(layout);
        var seven = Line((box.Right + 20, box.Top), (box.Right + 50, box.Top), (box.Right + 30, box.Bottom));
        bool asked = false;
        var reading = HandwritingReader.Read(new HandwritingPage { Layout = layout }, new[] { Through("A"), Through("3"), Through("5"), seven }, Writes(_ => asked = true, "7"));
        Assert.True(asked);
        Assert.True(reading.Success);
        Assert.Equal("7", reading.Source);
        Assert.Equal(3, reading.Erased.Count);
        asked = false;
        var partly = HandwritingReader.Read(new HandwritingPage { Layout = layout }, new[] { Through("A"), seven }, Writes(_ => asked = true, "7"));
        Assert.True(asked);
        Assert.False(partly.Success);
        Assert.False(partly.Unwritable);
    }
}
