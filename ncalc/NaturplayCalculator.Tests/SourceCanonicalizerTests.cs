using NaturplayCalculator.Expressions;
using NaturplayCalculator.History;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using Xunit;

namespace NaturplayCalculator.Tests;

// A formula from outside the keypad (an older session, a pasted text) gets the pair that the
// keypad writes with every fraction. From then on, a parenthesis the user adds around a
// fraction can never be taken for that pair.
public sealed class SourceCanonicalizerTests
{
    [Theory]
    [InlineData("1/2", "(1/2)")]
    [InlineData("1+2/(3)", "1+(2/(3))")]
    [InlineData("1/(2/(3))", "(1/((2/(3))))")]
    [InlineData("1/2/3", "(((1/2))/3)")]
    [InlineData("50/100", "(50/100)")]
    [InlineData("sin(1/2)", "sin((1/2))")]
    [InlineData("2^(1/2)", "2^((1/2))")]
    public void EveryFractionGetsThePairOfItsOwn(string source, string expected)
    {
        string normalized = SourceCanonicalizer.Normalize(source);
        Assert.Equal(expected, normalized);
        Assert.Empty(ExpressionPreview.Create(normalized, true).Formula.BareFractions);
        // Only that pair is added: the page shows the same formula, with the same value.
        Assert.Equal(ExpressionPreview.ToTex(source), ExpressionPreview.ToTex(normalized));
        Assert.Equal(new CalculationEngine().Evaluate(source).Value.Code, new CalculationEngine().Evaluate(normalized).Value.Code);
        Assert.Equal(normalized, SourceCanonicalizer.Normalize(normalized));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1+2")]
    [InlineData("6÷2")]
    [InlineData("2*(3/(4))")]
    [InlineData("((1)/(2))")]
    [InlineData("(((1)/(2)))^2")]
    [InlineData("{\"a\":\"1/2\"}")]
    [InlineData("<a>1/2</a>")]
    public void AFormulaTheKeypadWroteAndTextThatIsNotAFormulaAreUnchanged(string source) =>
        Assert.Equal(source, SourceCanonicalizer.Normalize(source));

    [Fact]
    public void RecallingAStoredCalculationGivesItsFractionsTheirOwnPair()
    {
        var session = new CalculatorSession();
        var record = new HistoryRecord { Input = "1+2/(3)", PreviousAnswer = new MathValue(0), Answer = new MathValue(5) };
        session.History.Add(record);
        using var workspace = new CalculatorWorkspace(session);
        workspace.Recall(record);
        Assert.Equal("1+(2/(3))", workspace.Session.Draft);
        Assert.True(workspace.Session.DraftIsSolved);
        // The stored record is not rewritten, and recalling it again changes nothing.
        Assert.Equal("1+2/(3)", record.Input);
        workspace.Recall(record);
        Assert.False(workspace.CanRedo);
        Assert.Equal("1+(2/(3))", workspace.Session.Draft);
    }

    [Fact]
    public void AStoredDraftGetsItsFractionsTheirOwnPairWhenTheSessionOpens()
    {
        using var workspace = new CalculatorWorkspace(new CalculatorSession { Draft = "1/2" });
        Assert.Equal("(1/2)", workspace.Session.Draft);
        Assert.False(workspace.CanUndo);
    }

    // An older version drew parentheses around a fraction under a power or a postfix sign
    // without storing them. They are stored now, so the page keeps showing them.
    [Theory]
    [InlineData("(1/(2))^2", "((1/(2)))^2")]
    [InlineData("(6/2)!", "((6/2))!")]
    [InlineData("2+(3/100)^(2)", "2+((3/100))^(2)")]
    [InlineData("((1/(2)))^2", "((1/(2)))^2")]
    [InlineData("1/2^2", "(1/2^2)")]
    public void AFractionUnderAPowerOrPostfixSignGetsTheParenthesesThePageNeeds(string source, string expected)
    {
        string normalized = SourceCanonicalizer.Normalize(source);
        Assert.Equal(expected, normalized);
        Assert.Equal(new CalculationEngine().Evaluate(source).Value.Code, new CalculationEngine().Evaluate(normalized).Value.Code);
        Assert.Equal(normalized, SourceCanonicalizer.Normalize(normalized));
    }
}
