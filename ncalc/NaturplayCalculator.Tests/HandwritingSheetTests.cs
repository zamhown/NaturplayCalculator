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
        var followed = SheetLayout.Reveal(close, 400, 300, new InkBounds(0, 20, 600, 80), caretX: 590);
        Assert.Equal(2, followed.Scale);
        Assert.Equal(400 - SheetLayout.Margin, 590 * followed.Scale + followed.X, 6);
    }

    [Fact]
    public void TheCaretOfAFormulaTooLongToShowIsKeptInSight()
    {
        var view = SheetLayout.Reveal(Plain, 400, 300, new InkBounds(0, 0, 4000, 100), caretX: 3990);
        Assert.Equal(SheetLayout.SmallestView, view.Scale, 6);
        Assert.Equal(400 - SheetLayout.Margin, 3990 * view.Scale + view.X, 6);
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
    public void ATallResultIsSetSmallerToFitItsStrip()
    {
        Assert.Equal(1, SheetLayout.ResultScale(40, 120));
        Assert.Equal(.75, SheetLayout.ResultScale(160, 120), 6);
        // Not smaller than can be read: what is still too tall is scrolled.
        Assert.Equal(SheetLayout.SmallestResult, SheetLayout.ResultScale(600, 120), 6);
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
