#nullable enable
using Naturplay.Handwriting;
using NaturplayCalculator.Presentation.Handwriting;
using Xunit;

namespace NaturplayCalculator.Tests;

// The sheet for handwriting has two parts: the paper, which is written on and can be moved
// and enlarged, and a strip under it for what does not belong to the writing: the value of
// the formula and its other readings. Nothing lies over the paper, and the view follows the
// formula only as far as it must.
public sealed class SheetLayoutTests
{
    private static readonly SheetView Plain = new(1, 0, 0);

    [Fact]
    public void AFormulaThatShowsIsLeftWhereItIs()
    {
        Assert.Equal(Plain, SheetLayout.Reveal(Plain, 400, 300, new InkBounds(40, 60, 200, 120)));
        var moved = new SheetView(1.5, -30, 20);
        Assert.Equal(moved, SheetLayout.Reveal(moved, 400, 300, new InkBounds(40, 60, 200, 120)));
    }

    [Fact]
    public void AFormulaCutOffIsBroughtInByAsMuchAsItIsCut()
    {
        // The strip under the paper grew: the paper that shows is 200 high, and the formula ends at 260.
        var view = SheetLayout.Reveal(Plain, 400, 200, new InkBounds(40, 180, 200, 260));
        Assert.Equal(new SheetView(1, 0, -(260 + SheetLayout.Margin - 200)), view);
        // To the right, and seen enlarged: paper units count twice.
        var enlarged = SheetLayout.Reveal(new SheetView(2, 0, 0), 400, 300, new InkBounds(100, 20, 210, 60));
        Assert.Equal(new SheetView(2, -(420 + SheetLayout.Margin - 400), 0), enlarged);
    }

    [Fact]
    public void AFormulaLargerThanThePaperThatShowsIsSeenFromFurtherAway()
    {
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 752, 100));
        Assert.Equal(.5, view.Scale, 6);
        // All of it shows, inside the margins.
        Assert.True(0 * view.Scale + view.X >= SheetLayout.Margin - 1e-6 && 752 * view.Scale + view.X <= 400 - SheetLayout.Margin + 1e-6);
        Assert.True(0 * view.Scale + view.Y >= SheetLayout.Margin - 1e-6 && 100 * view.Scale + view.Y <= 300 - SheetLayout.Margin + 1e-6);
        // Never from further than the smallest view: then its beginning shows.
        var far = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 4000, 100));
        Assert.Equal(SheetLayout.SmallestView, far.Scale, 6);
        Assert.Equal(SheetLayout.Margin, far.X, 6);
    }

    [Fact]
    public void AViewTheWriterEnlargedKeepsItsSize()
    {
        // Looking closely at a part of a long formula: the view is the writer's.
        var close = new SheetView(2, -300, 0);
        Assert.Equal(close, SheetLayout.Reveal(close, 400, 300, new InkBounds(0, 20, 600, 80)));
        // But a caret that is typed at stays in sight.
        var followed = SheetLayout.Reveal(close, 400, 300, new InkBounds(0, 20, 600, 80), caret: new InkBounds(590, 20, 590, 80));
        Assert.Equal(2, followed.Scale);
        Assert.Equal(400 - SheetLayout.Margin, 590 * followed.Scale + followed.X, 6);
    }

    [Fact]
    public void TheCaretOfAFormulaTooLongToShowIsKeptInSight()
    {
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 4000, 100), caret: new InkBounds(3990, 0, 3990, 100));
        Assert.Equal(SheetLayout.SmallestView, view.Scale, 6);
        Assert.Equal(400 - SheetLayout.Margin, 3990 * view.Scale + view.X, 6);
    }

    [Fact]
    public void TheCaretOfAFormulaTooTallToShowIsKeptInSight()
    {
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 100, 1000), caret: new InkBounds(50, 940, 50, 1000), smallest: .6);
        Assert.Equal(.6, view.Scale, 6);
        Assert.Equal(300 - SheetLayout.Margin, 1000 * view.Scale + view.Y, 6);
        Assert.Equal(SheetLayout.Margin, view.X, 6);
    }

    [Fact]
    public void TypeIsNotTakenFurtherAwayThanItCanBeRead()
    {
        Assert.Equal(.6, SheetLayout.Readable(40, 24), 6);
        Assert.Equal(1, SheetLayout.Readable(16, 24), 6);
        Assert.Equal(SheetLayout.SmallestView, SheetLayout.Readable(400, 24), 6);
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 4000, 100), smallest: SheetLayout.Readable(40, 24));
        Assert.Equal(.6, view.Scale, 6);
        Assert.Equal(SheetLayout.Margin, view.X, 6);
        var far = new SheetView(.5, 12, 12);
        Assert.Equal(far, SheetLayout.Reveal(far, 400, 300, new InkBounds(0, 0, 4000, 100), smallest: .6));
    }

    [Fact]
    public void AViewTakenFurtherAwayForTheFormulaComesBackWithIt()
    {
        var far = new SheetView(.5, 12, 100);
        var back = SheetLayout.Reveal(far, 400, 300, new InkBounds(0, 0, 200, 60), enlarge: true);
        Assert.Equal(new SheetView(1, 12, 100), back);
        var partly = SheetLayout.Reveal(far, 400, 300, new InkBounds(0, 0, 470, 60), enlarge: true);
        Assert.Equal(376.0 / 470, partly.Scale, 6);
        var set = SheetLayout.Reveal(new SheetView(.5, -30, 100), 400, 300, new InkBounds(100, 0, 300, 60), enlarge: true);
        Assert.Equal(1, set.Scale, 6);
        Assert.Equal(100 * .5 - 30, 100 * set.Scale + set.X, 6);
        Assert.Equal(far, SheetLayout.Reveal(far, 400, 300, new InkBounds(0, 0, 200, 60)));
        var close = new SheetView(2, 0, 0);
        Assert.Equal(close, SheetLayout.Reveal(close, 400, 300, new InkBounds(10, 10, 100, 60), enlarge: true));
    }

    [Fact]
    public void TheStripTakesTheRoomASolvedFormulaLeaves()
    {
        Assert.Equal(135, SheetLayout.StripLimit(300, 32, 60, solved: false), 6);
        Assert.Equal(300 - 32 - 60 - 2 * SheetLayout.Margin, SheetLayout.StripLimit(300, 32, 60, solved: true), 6);
        Assert.Equal(135, SheetLayout.StripLimit(300, 32, 250, solved: true), 6);
    }

    [Fact]
    public void TheStepsScrollInWhatTheResultLeavesAndInNoLessThanALine()
    {
        Assert.Equal(80, SheetLayout.StepsRoom(limit: 120, result: 40, line: 30), 6);
        Assert.Equal(30, SheetLayout.StepsRoom(limit: 120, result: 100, line: 30), 6);
        Assert.Equal(30, SheetLayout.StepsRoom(limit: 20, result: 40, line: 30), 6);
    }

    [Fact]
    public void AFormulaThatFitsOnlyWithoutTheMarginsIsCentredRatherThanCut()
    {
        var tall = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(20, 0, 120, 290), smallest: 1);
        Assert.Equal(new SheetView(1, 0, 5), tall);
        var under = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(20, 0, 120, 260), top: 32, smallest: 1);
        Assert.Equal(32 + 4, under.Y, 6);
        var wide = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 20, 390, 80), smallest: 1);
        Assert.Equal(5, wide.X, 6);
        // Larger than the paper itself: its beginning shows, at the margin.
        var larger = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 20, 500, 80), smallest: 1);
        Assert.Equal(SheetLayout.Margin, larger.X, 6);
    }

    [Fact]
    public void TheFormulaKeepsClearOfTheTitleBarOverThePaper()
    {
        // The paper reaches up under a title bar 32 high: it shows there, but nothing can be pressed.
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(40, 10, 200, 60), top: 32);
        Assert.Equal(new SheetView(1, 0, 32 + SheetLayout.Margin - 10), view);
        // And a formula is too tall when it does not fit under the title bar.
        var tall = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 100, 488), top: 32);
        Assert.Equal(.5, tall.Scale, 6);
        Assert.Equal(32 + SheetLayout.Margin, 0 * tall.Scale + tall.Y, 6);
    }

    [Fact]
    public void ScrollingMovesThePaperByAsMuchAndLeavesItsSize()
    {
        Assert.Equal(new SheetView(.5, 95, 93), SheetLayout.Scroll(new SheetView(.5, 125, 81), -30, 12));
        Assert.Equal(Plain, SheetLayout.Scroll(Plain, 0, 0));
    }

    [Fact]
    public void ZoomingKeepsThePlaceUnderThePointerWhereItIs()
    {
        var view = SheetLayout.Zoom(Plain, 250, 161, .5);
        Assert.Equal(new SheetView(.5, 125, 80.5), view);
        var closer = SheetLayout.Zoom(new SheetView(2, -300, 40), 100, 60, 1.5);
        Assert.Equal(3, closer.Scale, 6);
        Assert.Equal((100 - -300) / 2.0, (100 - closer.X) / closer.Scale, 6);
        Assert.Equal((60 - 40) / 2.0, (60 - closer.Y) / closer.Scale, 6);
        var far = SheetLayout.Zoom(view, 250, 161, .01);
        Assert.Equal(SheetLayout.SmallestView, far.Scale, 6);
        Assert.Equal(250, (250 - far.X) / far.Scale, 6);
        Assert.Equal(SheetLayout.LargestView, SheetLayout.Zoom(view, 10, 10, 1000).Scale, 6);
    }

    [Fact]
    public void APinchEnlargesByItsMagnificationAboutThePointer()
    {
        var view = SheetLayout.Pinch(new SheetView(2, -300, 40), 100, 60, .25);
        Assert.Equal(2.5, view.Scale, 6);
        Assert.Equal((100 - -300) / 2.0, (100 - view.X) / view.Scale, 6);
        Assert.Equal((60 - 40) / 2.0, (60 - view.Y) / view.Scale, 6);
        var back = SheetLayout.Pinch(SheetLayout.Pinch(Plain, 250, 161, .25), 250, 161, -.2);
        Assert.Equal(1, back.Scale, 6);
        Assert.Equal(0, back.X, 6);
        Assert.Equal(0, back.Y, 6);
        Assert.Equal(SheetLayout.SmallestView, SheetLayout.Pinch(Plain, 250, 161, -3).Scale, 6);
        Assert.Equal(SheetLayout.LargestView, SheetLayout.Pinch(Plain, 250, 161, 30).Scale, 6);
        Assert.Equal(Plain, SheetLayout.Pinch(Plain, 250, 161, 0));
    }

    [Fact]
    public void ATallResultIsSetSmallerToFitItsStrip()
    {
        Assert.Equal(1, SheetLayout.ResultScale(40, 120));
        Assert.Equal(.75, SheetLayout.ResultScale(160, 120), 6);
        // Not smaller than can be read: what is still too tall is scrolled.
        Assert.Equal(SheetLayout.SmallestResult, SheetLayout.ResultScale(600, 120), 6);
    }

    [Fact]
    public void AResultGivesRoomToTheStepsBeforeTheyAreScrolled()
    {
        Assert.Equal(1, SheetLayout.ResultScale(90, 180, steps: 80));
        Assert.Equal(80.0 / 90, SheetLayout.ResultScale(90, 180, steps: 100), 6);
        Assert.Equal(SheetLayout.SmallestResult, SheetLayout.ResultScale(90, 180, steps: 170), 6);
    }

    [Fact]
    public void TheOtherReadingsStandBesideTheResultWhereThereIsRoom()
    {
        Assert.True(SheetLayout.Beside(result: 80, choices: 150, available: 340));
        Assert.False(SheetLayout.Beside(result: 220, choices: 150, available: 340));
        // Without a result they have the line to themselves.
        Assert.True(SheetLayout.Beside(result: 0, choices: 300, available: 340));
    }
}

public sealed class SheetPointerTests
{
    [Fact]
    public void TheHandWritesUnlessItIsToldToSelect()
    {
        Assert.Equal(SheetAction.Write, SheetPointer.Begin(mouse: true, left: true, shift: false, canRead: true));
        Assert.Equal(SheetAction.Write, SheetPointer.Begin(mouse: false, left: false, shift: false, canRead: true));
        Assert.Equal(SheetAction.Select, SheetPointer.Begin(mouse: true, left: true, shift: true, canRead: true));
        Assert.Equal(SheetAction.Select, SheetPointer.Begin(mouse: false, left: false, shift: true, canRead: true));
        Assert.Equal(SheetAction.Select, SheetPointer.Begin(mouse: true, left: true, shift: false, canRead: false));
        Assert.Equal(SheetAction.Select, SheetPointer.Begin(mouse: false, left: false, shift: false, canRead: false));
    }

    [Fact]
    public void TheOtherButtonsOfTheMouseDragThePaper()
    {
        Assert.Equal(SheetAction.Pan, SheetPointer.Begin(mouse: true, left: false, shift: false, canRead: true));
        Assert.Equal(SheetAction.Pan, SheetPointer.Begin(mouse: true, left: false, shift: true, canRead: false));
    }

    [Fact]
    public void APointerThatWentNowhereTapped()
    {
        Assert.True(SheetPointer.IsTap(0));
        Assert.True(SheetPointer.IsTap(SheetPointer.TapReach - .01));
        Assert.False(SheetPointer.IsTap(SheetPointer.TapReach));
    }
}
