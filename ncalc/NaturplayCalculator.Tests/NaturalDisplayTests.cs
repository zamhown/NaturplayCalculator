using NaturplayCalculator.Expressions;
using Xunit;

namespace NaturplayCalculator.Tests;

// What is shown is what is stored. The page draws a parenthesis exactly where the source
// has one; only the pairs that a two-dimensional structure draws itself are positional.
public sealed class NaturalDisplayTests
{
    private static string Tex(string source) => ExpressionPreview.Create(source, true).Formula.Latex;

    [Theory]
    [InlineData("9+(((((6)))))", @"9+\left(\left(\left(\left(\left(6\right)\right)\right)\right)\right)")]
    [InlineData("(1+2)", @"\left(1+2\right)")]
    [InlineData("(1)", @"\left(1\right)")]
    [InlineData("(1+2)+3", @"\left(1+2\right)+3")]
    [InlineData("2*(1)", @"2\times \left(1\right)")]
    [InlineData("2+(3)", @"2+\left(3\right)")]
    [InlineData("()", @"\left(\phantom{0}\right)")]
    [InlineData("2*()", @"2\times \left(\phantom{0}\right)")]
    [InlineData("sin(30)", @"\sin \left(30\right)")]
    [InlineData("sin()", @"\sin \left(\phantom{0}\right)")]
    [InlineData("sin((30))", @"\sin \left(\left(30\right)\right)")]
    [InlineData("sin((30+1))", @"\sin \left(\left(30+1\right)\right)")]
    [InlineData("sin(sin(1))", @"\sin \left(\sin \left(1\right)\right)")]
    [InlineData("(1+2)^2", @"\left(1+2\right)^{2}")]
    [InlineData("((1+2))^2", @"\left(\left(1+2\right)\right)^{2}")]
    [InlineData("(2+3)!", @"\left(2+3\right)!")]
    public void EveryParenthesisInTheSourceIsDrawn(string source, string expected) => Assert.Equal(expected, Tex(source));

    // Spaces beside a parenthesis do not change what the pair is.
    [Theory]
    [InlineData("sin(((2)/(3)) )", @"\sin \left({\frac{2}{3}}\right)")]
    [InlineData("( ((2)/(3)) )", @"\left({\frac{2}{3}}\right)")]
    [InlineData("( (1+2) )", @"\left(\left(1+2\right)\right)")]
    public void SpacesBesideAParenthesisDoNotChangeItsRole(string source, string expected)
    {
        Assert.Equal(expected, Tex(source));
        Assert.Empty(ExpressionPreview.Create(source, true).Formula.BareFractions);
    }

    [Theory]
    [InlineData("9+(6", @"9+\left(6\right.")]
    [InlineData("((1+2", @"\left(\left(1+2\right.\right.")]
    [InlineData("sin(30", @"\sin \left(30\right.")]
    [InlineData("(", @"\left(\phantom{0}\right.")]
    public void AnUnclosedParenthesisIsDrawnWithoutAClosingOne(string source, string expected) => Assert.Equal(expected, Tex(source));

    [Theory]
    [InlineData("2*-3", @"2\times -3")]
    [InlineData("2--3", @"2--3")]
    [InlineData("6÷-2", @"6\div -2")]
    [InlineData("--3", @"--3")]
    [InlineData("sin30", @"\sin 30")]
    public void NoParenthesisIsDrawnThatTheSourceLacks(string source, string expected) => Assert.Equal(expected, Tex(source));

    // The pair that delimits a slot of a two-dimensional structure is drawn by the structure.
    [Theory]
    [InlineData("1/(2)", @"\frac{1}{2}")]
    [InlineData("(1+2)/(3)", @"\frac{1+2}{3}")]
    [InlineData("2^(3)", @"2^{3}")]
    [InlineData("sqrt(2)", @"\sqrt{2}")]
    [InlineData("Abs(1-5)", @"\left|1-5\right|")]
    [InlineData("8 yroot (3)", @"\sqrt[3]{8}")]
    [InlineData("(5+1) nCr (2)", @"\mathrm{C}_{5+1}^{2}")]
    public void ASlotDelimiterIsNotDrawn(string source, string expected) => Assert.Equal(expected, Tex(source));

    // A second pair inside a slot is a parenthesis of its own.
    [Theory]
    [InlineData("1/((2+3))", @"\frac{1}{\left(2+3\right)}")]
    [InlineData("((1+2))/(3)", @"\frac{\left(1+2\right)}{3}")]
    [InlineData("2^((1+2))", @"2^{\left(1+2\right)}")]
    [InlineData("sqrt((2+1))", @"\sqrt{\left(2+1\right)}")]
    public void AParenthesisInsideASlotIsDrawn(string source, string expected) => Assert.Equal(expected, Tex(source));

    [Theory]
    [InlineData("()/()")]
    [InlineData("(()/())")]
    [InlineData("1/()")]
    [InlineData("2^()")]
    [InlineData("^()")]
    [InlineData("e^()")]
    [InlineData("10^()")]
    [InlineData("2 yroot ()")]
    [InlineData("() yroot ()")]
    [InlineData("sqrt()")]
    [InlineData("^2")]
    [InlineData("!")]
    public void AnEmptySlotIsABarePlaceholder(string source)
    {
        string tex = Tex(source);
        Assert.DoesNotContain(@"\left(", tex);
        Assert.Contains(@"\phantom{0}", tex);
    }

    // The innermost pair around one whole fraction is the fraction's own: the keypad writes
    // it with every fraction, and the fraction bar is what the page shows for it.
    [Theory]
    [InlineData("(1/(2))", @"{\frac{1}{2}}")]
    [InlineData("((1)/(2))", @"{\frac{1}{2}}")]
    [InlineData("2*(3/(4))", @"2\times {\frac{3}{4}}")]
    [InlineData("6÷(2/(3))", @"6\div {\frac{2}{3}}")]
    [InlineData("1/((2/(3)))", @"\frac{1}{{\frac{2}{3}}}")]
    [InlineData("(((1/(2)))/(3))", @"{\frac{{\frac{1}{2}}}{3}}")]
    [InlineData("sin((1/(2)))", @"\sin \left({\frac{1}{2}}\right)")]
    public void AFractionsOwnPairIsNotDrawn(string source, string expected) => Assert.Equal(expected, Tex(source));

    [Theory]
    [InlineData("((1/(2)))", @"\left({\frac{1}{2}}\right)")]
    [InlineData("((1/(2)))^2", @"\left({\frac{1}{2}}\right)^{2}")]
    [InlineData("2*((3/(4)))", @"2\times \left({\frac{3}{4}}\right)")]
    [InlineData("1/(((2/(3))))", @"\frac{1}{\left({\frac{2}{3}}\right)}")]
    public void AParenthesisAroundAFractionIsDrawn(string source, string expected) => Assert.Equal(expected, Tex(source));

    [Theory]
    [InlineData("1+2/(3)", 2, 7)]
    [InlineData("1/2", 0, 3)]
    [InlineData("1/(2/(3))", 3, 8)]
    [InlineData("50/100", 0, 6)]
    public void AFractionWithoutItsOwnPairIsReported(string source, int start, int end)
    {
        var bare = ExpressionPreview.Create(source, true).Formula.BareFractions;
        Assert.Contains(bare, span => span.Start == start && span.End == end);
    }

    [Theory]
    [InlineData("(1/(2))")]
    [InlineData("1+(2/(3))")]
    [InlineData("(1/((2/(3))))")]
    [InlineData("6÷2")]
    public void AFractionWithItsOwnPairIsNotReported(string source) =>
        Assert.Empty(ExpressionPreview.Create(source, true).Formula.BareFractions);

    [Theory]
    [InlineData("(50/100)", @"{50\%}")]
    [InlineData("200*(5/100)", @"200\times {5\%}")]
    [InlineData("((5/100))^2", @"\left({5\%}\right)^{2}")]
    [InlineData("((1+2)/100)", @"{\left(1+2\right)\%}")]
    [InlineData("(/100)", @"{\phantom{0}\%}")]
    public void ThePercentKeyIsWrittenAsAPercentSign(string source, string expected) => Assert.Equal(expected, Tex(source));

    [Theory]
    [InlineData("50÷100", @"50\div 100")]
    [InlineData("(50/(100))", @"{\frac{50}{100}}")]
    [InlineData("(50/1000)", @"{\frac{50}{1000}}")]
    public void ADivisionByOneHundredWrittenAnotherWayIsNotAPercentage(string source, string expected) => Assert.Equal(expected, Tex(source));
}
