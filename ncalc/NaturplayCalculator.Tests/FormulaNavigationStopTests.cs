using System.Collections.Generic;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Input;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class FormulaNavigationStopTests
{
    private static FormulaCaretMap Map(string source, double size = 24)
    {
        var formula = ExpressionPreview.Create(source, true, true).Formula;
        return new FormulaCaretMap(source, formula, new TexLayoutEngine().Render(formula.Latex, size));
    }

    private static FormulaEditSession Edit(string source, FormulaCaretSlot slot) =>
        new(source, slot.Region, slot.TextIndex, slot.FollowsFraction, slot.FollowsStructure);

    private static FormulaCaretSlot InBuffer(FormulaCaretMap map, string source, string buffer, bool end = false) =>
        (end ? map.Slots.Reverse() : map.Slots).First(s => s.Region != null && Edit(source, s).Buffer == buffer);

    private static List<FormulaCaretSlot> Walk(FormulaCaretMap map, int direction)
    {
        var result = new List<FormulaCaretSlot>();
        var current = direction < 0 ? map.Slots.Last() : map.Slots.First();
        for (int i = 0; i <= map.Slots.Count; i++)
        {
            Assert.DoesNotContain(current, result);
            result.Add(current);
            if (direction < 0 ? current.IsRootStart : current.IsRootEnd) return result;
            current = map.Move(current, direction);
        }
        Assert.Fail("Navigation did not reach the expression boundary.");
        return result;
    }

    [Theory]
    [InlineData(12)][InlineData(24)][InlineData(48)]
    public void FractionInAnInvisibleGroupHasOnlyTenMeaningfulStops(double size)
    {
        const string source = "8+6÷(6/(3))";
        var map = Map(source, size);
        var right = Walk(map, 1);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 8, 9, 11 }, right.Select(s => s.TextIndex));
        Assert.Equal(new[] { source, source, source, source, source, "6", "6", "3", "3", source },
            right.Select(s => Edit(source, s).Buffer));
        Assert.Equal(right.AsEnumerable().Reverse(), Walk(map, -1));
        Assert.All(right, s => Assert.Equal(source, Edit(source, s).Source));
    }

    [Theory]
    [InlineData("8+6÷(6/(3))", "6/(3)")]
    [InlineData("8+6÷((6)/(3))", "(6)/(3)")]
    [InlineData("2+(6/(3))+5", "6/(3)")]
    public void ClickHomeEndAndScopeExitResolveAFractionsOwnPairToTheVisibleParent(string source, string hiddenBuffer)
    {
        var map = Map(source);
        foreach (bool end in new[] { false, true })
        {
            var hidden = InBuffer(map, source, hiddenBuffer, end);
            var clicked = map.FromGeometry(hidden.Geometry);
            Assert.Null(clicked.Region);
            Assert.Equal(source, Edit(source, clicked).Buffer);
            Assert.Same(clicked, map.RowBoundary(hidden, end));
            Assert.Equal(end ? source.LastIndexOf(')') + 1 : source.IndexOf('('), clicked.TextIndex);
        }
    }

    [Theory]
    [InlineData(false)][InlineData(true)]
    public void ExplicitScopeExitSkipsTheHiddenFractionContainer(bool after)
    {
        const string source = "8+6÷(6/(3))";
        var map = Map(source);
        var child = InBuffer(map, source, "3", true);
        var parent = map.ParentScope(Edit(source, child), child, after);
        Assert.NotNull(parent);
        Assert.Null(parent.Region);
        Assert.Equal(after ? source.Length : 4, parent.TextIndex);
    }

    [Fact]
    public void ExistingParenthesesAroundTheNumeratorDoNotAddNavigationSteps()
    {
        const string source = "8+6÷((6)/(3))";
        var map = Map(source);
        var right = Walk(map, 1);
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 6, 7, 10, 11, 13 }, right.Select(s => s.TextIndex));
        Assert.Equal(new[] { source, source, source, source, source, "6", "6", "3", "3", source },
            right.Select(s => Edit(source, s).Buffer));
        Assert.Equal(right.AsEnumerable().Reverse(), Walk(map, -1));
    }

    [Fact]
    public void TypingAfterLeavingTheDenominatorContinuesOutsideTheDivision()
    {
        const string source = "8+6÷(6/(3))";
        var map = Map(source);
        var parent = map.Move(InBuffer(map, source, "3", true), 1);
        Assert.Null(parent.Region);
        Assert.True(parent.FollowsFraction);
        Assert.True(parent.FollowsStructure);
        var edit = Edit(source, parent);
        Assert.Equal("8+6÷(6/(3))+4", edit.InsertKey(edit.Caret, 0, "+4").Text);
    }

    [Theory]
    [InlineData("sqrt(1/2)", "1", "1/2")]
    [InlineData("sin(1/2)", "1", "1/2")]
    [InlineData("(1/2)/(3/4)", "1", "1/2")]
    [InlineData("2^(1/2)", "1", "1/2")]
    [InlineData("(1/2,3,,4,5)", "1", "1/2")]
    public void RealOperandContainersRemainSeparateFromTheirParents(string source, string childBuffer, string parentBuffer)
    {
        var map = Map(source);
        var child = InBuffer(map, source, childBuffer);
        var parent = map.Move(child, -1);
        Assert.NotNull(parent.Region);
        Assert.Equal(parentBuffer, Edit(source, parent).Buffer);
        Assert.Same(child, map.Move(parent, 1));
        Assert.Same(parent, map.FromGeometry(parent.Geometry));
    }

    [Theory]
    [InlineData("2+(sqrt(9))+5", "sqrt(9)")]
    [InlineData("2+(2^3)+5", "2^3")]
    [InlineData("2+((6/(3)))+5", "(6/(3))")]
    public void AWrittenParenthesisIsItsOwnEditableContainer(string source, string buffer)
    {
        var map = Map(source);
        foreach (bool end in new[] { false, true })
        {
            var inside = InBuffer(map, source, buffer, end);
            Assert.NotNull(inside.Region);
            // The stop inside the parenthesis is not the stop outside it.
            Assert.Same(inside, map.FromGeometry(inside.Geometry));
            Assert.Equal(end ? source.LastIndexOf(')') : source.IndexOf('(') + 1, inside.TextIndex);
        }
    }

    [Fact]
    public void AWrittenParenthesisHasStopsOnBothSidesAndAFractionsOwnPairHasNone()
    {
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, Walk(Map("2+(3+4)+5"), 1).Select(s => s.TextIndex));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 6, 7, 9, 10, 11 }, Walk(Map("2+(3/(4))+5"), 1).Select(s => s.TextIndex));
        const string visible = "(2+3)*5";
        var visibleMap = Map(visible);
        var inside = visibleMap.Move(visibleMap.Slots.First(), 1);
        Assert.Equal("2+3", Edit(visible, inside).Buffer);
        Assert.Equal(1, inside.TextIndex);
        Assert.Same(inside, visibleMap.FromGeometry(inside.Geometry));
    }
    [Theory]
    [InlineData("()/()", 2)]
    [InlineData("8+()/()", 2)]
    [InlineData("2^()", 1)]
    [InlineData("sqrt()", 1)]
    [InlineData("(,,,)", 4)]
    public void EachEmptyOperandHasOneEditableStop(string source, int expectedEmptyCount)
    {
        var map = Map(source);
        var right = Walk(map, 1);
        var empty = right.Where(s => s.Region != null && Edit(source, s).Buffer.Length == 0).ToArray();
        Assert.Equal(expectedEmptyCount, empty.Length);
        Assert.Equal(expectedEmptyCount, empty.Select(s => s.Geometry.Row).Distinct().Count());
        Assert.Equal(right.AsEnumerable().Reverse(), Walk(map, -1));
        foreach (var slot in empty) Assert.Same(slot, map.FromGeometry(slot.Geometry));
    }

    [Fact]
    public void EmptyMatrixCellsWithTheSameSourceIndexKeepTheirColumns()
    {
        const string source = "(,,,)";
        var map = Map(source);
        var cells = Walk(map, 1).Where(s => s.Region != null).ToArray();
        Assert.Equal(4, cells.Length);
        Assert.Equal(cells[0].TextIndex, cells[1].TextIndex);
        for (int column = 0; column < 2; column++)
        {
            Assert.Same(cells[column + 2], map.MoveVertical(cells[column], 1));
            Assert.Same(cells[column], map.MoveVertical(cells[column + 2], -1));
            var next = Map(source);
            var restored = next.FromSession(Edit(source, cells[column]), cells[column]);
            Assert.Equal(cells[column].Geometry.Row, restored.Geometry.Row);
        }
    }

    // Parentheses and slot delimiters come in pairs, so Backspace beside a structure
    // steps into it; the pair goes when what it holds is gone.
    [Theory]
    [InlineData("((1)/(2))+3", 9, 7)]
    [InlineData("sin(30)", 7, 6)]
    [InlineData("(1+2)", 5, 4)]
    [InlineData("2^(3)", 5, 4)]
    [InlineData("sqrt(9)", 7, 6)]
    [InlineData("2*(3+4)", 7, 6)]
    public void BackspaceAfterAStructureEntersItInsteadOfRemovingItsDelimiter(string source, int caret, int entered)
    {
        var map = Map(source);
        var next = map.EnterForDeletion(map.FromText(caret, preferRootScope: true), backward: true);
        Assert.NotNull(next);
        Assert.NotNull(next.Region);
        Assert.Equal(entered, next.TextIndex);
    }

    [Theory]
    [InlineData("2+((1)/(2))", 2, 4)]
    [InlineData("(1+2)*3", 0, 1)]
    public void DeleteBeforeAStructureEntersIt(string source, int caret, int entered)
    {
        var map = Map(source);
        var next = map.EnterForDeletion(map.FromText(caret, preferRootScope: true), backward: false);
        Assert.NotNull(next);
        Assert.Equal(entered, next.TextIndex);
    }

    [Theory]
    [InlineData("12+3", 2, true)]
    [InlineData("5!", 2, true)]
    [InlineData("2^3", 3, true)]
    [InlineData("12+3", 2, false)]
    // An empty structure is removed as a whole instead.
    [InlineData("2+()", 4, true)]
    [InlineData("(()/())", 7, true)]
    [InlineData("((1)/())", 8, true)]
    public void OrdinaryCharactersAndEmptyStructuresAreDeletedDirectly(string source, int caret, bool backward)
    {
        var map = Map(source);
        Assert.Null(map.EnterForDeletion(map.FromText(caret, preferRootScope: true), backward));
    }

    // A percentage is a value with a sign after it. There is no place to write between the
    // two: the cursor stands before the value or after the sign.
    [Theory]
    [InlineData("(50/100)+1", new[] { 0, 8, 9, 10 })]
    [InlineData("2*(5/100)", new[] { 0, 1, 2, 9 })]
    // A parenthesis written around the value keeps its own places.
    [InlineData("((1+2)/100)", new[] { 0, 2, 3, 4, 5, 11 })]
    public void APercentageHasNoStopBetweenItsValueAndItsSign(string source, int[] expected)
    {
        var map = Map(source);
        var right = Walk(map, 1);
        Assert.Equal(expected, right.Select(s => s.TextIndex));
        Assert.Equal(right.AsEnumerable().Reverse(), Walk(map, -1));
        foreach (var slot in map.Slots) Assert.Contains(map.FromGeometry(slot.Geometry), right);
    }
}
