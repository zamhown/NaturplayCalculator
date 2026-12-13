using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Input;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class FormulaSelectionTests
{
    private static FormulaCaretMap Map(string source)
    {
        var formula = ExpressionPreview.Create(source, true, true).Formula;
        return new FormulaCaretMap(source, formula, new TexLayoutEngine().Render(formula.Latex));
    }
    private static FormulaCaretSlot In(FormulaCaretMap map, string source, string buffer, int position) =>
        map.Slots.First(s => s.TextIndex == position && s.Region != null
            && new FormulaEditSession(source, s.Region, s.TextIndex).Buffer == buffer);
    private static string Replace(string source, FormulaSelection selection, string value) =>
        new FormulaEditSession(source, selection.Region, selection.Start).Insert(selection.Start, selection.Length, value).Text;

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void SelectingDigitsInsideADenominatorReplacesOnlyThoseDigits(bool reverse)
    {
        const string source = "8/(12+3)";
        var map = Map(source);
        var start = In(map, source, "12+3", 3);
        var end = In(map, source, "12+3", 5);
        var selection = reverse ? map.SelectBetween(end, start) : map.SelectBetween(start, end);
        Assert.Equal(3, selection.Start);
        Assert.Equal(2, selection.Length);
        Assert.NotNull(selection.Region);
        Assert.Equal("8/(6+3)", Replace(source, selection, "6"));
    }

    [Fact]
    public void CrossingFractionRowsSelectsTheCompleteFraction()
    {
        const string source = "8+6÷(6/(3))";
        var map = Map(source);
        var selection = map.SelectBetween(In(map, source, "6", 5), In(map, source, "3", 9));
        Assert.Equal("6/(3)", source.Substring(selection.Start, selection.Length));
        Assert.Equal("8+6÷(4)", Replace(source, selection, "4"));
        Assert.Equal(selection.Anchor.Geometry.Row, selection.Focus.Geometry.Row);
    }

    [Fact]
    public void CrossingFromTheParentIntoAFractionSelectsOneWholeOperand()
    {
        const string source = "1/2+3";
        var map = Map(source);
        var selection = map.SelectBetween(map.FromText(0), In(map, source, "2", 3));
        Assert.Null(selection.Region);
        Assert.Equal(0, selection.Start);
        Assert.Equal(3, selection.Length);
        Assert.Equal("7+3", Replace(source, selection, "7"));
    }

    [Fact]
    public void LeavingARadicalDuringSelectionIncludesItsPrefixAndClosingDelimiter()
    {
        const string source = "sqrt(12)+3";
        var map = Map(source);
        var selection = map.SelectBetween(In(map, source, "12", 6), map.FromText(8, true));
        Assert.Equal("sqrt(12)", source.Substring(selection.Start, selection.Length));
        Assert.Equal("4+3", Replace(source, selection, "4"));
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void IndexedRootSelectionUsesSourceRangesEvenThoughDisplayOrderIsReversed(bool reverse)
    {
        const string source = "8yroot3";
        var map = Map(source);
        var radicand = In(map, source, "8", 1);
        var degree = In(map, source, "3", 6);
        var selection = reverse ? map.SelectBetween(radicand, degree) : map.SelectBetween(degree, radicand);
        Assert.Equal(0, selection.Start);
        Assert.Equal(source.Length, selection.Length);
        Assert.Equal("2", Replace(source, selection, "2"));
    }

    [Fact]
    public void ShiftNavigationTreatsATemplateAsOneOperandAndCanShrinkBackToTheAnchor()
    {
        var map = Map("1/2+3");
        var start = map.FromText(0);
        var focus = map.MoveSelection(start, 1);
        Assert.Null(focus.Region);
        Assert.Equal(3, focus.TextIndex);
        Assert.Equal(3, map.SelectBetween(start, focus).Length);
        var back = map.MoveSelection(focus, -1);
        Assert.Same(start, back);
        Assert.Equal(0, map.SelectBetween(start, back).Length);
    }

    [Fact]
    public void SelectionHighlightFollowsTheSelectedGlyphsAndIncludesAFractionBar()
    {
        const string source = "12/3+4";
        var map = Map(source);
        var number = map.SelectionBounds(0, 2);
        Assert.Equal(2, number.Count);
        Assert.Equal(number[0].Y, number[1].Y);
        var fraction = map.SelectionBounds(0, 4);
        Assert.True(fraction.Count > number.Count + 1);
        Assert.Contains(fraction, r => r.Height < number[0].Height / 4);
        Assert.Empty(map.SelectionBounds(0, 0));
    }

    [Fact]
    public void ASelectionAnchorSurvivesAnUnchangedFormulaRerender()
    {
        const string source = "1/2+3";
        var oldMap = Map(source);
        var map = Map(source);
        var selection = map.SelectBetween(oldMap.FromText(source.Length), In(map, source, "2", 2));
        Assert.Equal(0, selection.Start);
        Assert.Equal(source.Length, selection.Length);
        Assert.Equal("7", Replace(source, selection, "7"));
    }

    [Theory]
    [InlineData("2^3+4", "3", 2, "2^3+4")]
    [InlineData("(1,2,,3,4)+5", "4", 8, "(1,2,,3,4)+5")]
    public void SelectingBackwardsIntoAnOperandKeepsItsEnclosingTemplateValid(string source, string buffer, int at, string expected)
    {
        var map = Map(source);
        var selection = map.SelectBetween(map.FromText(source.Length), In(map, source, buffer, at));
        Assert.Equal(expected, source.Substring(selection.Start, selection.Length));
        Assert.Equal("6", Replace(source, selection, "6"));
    }
}
