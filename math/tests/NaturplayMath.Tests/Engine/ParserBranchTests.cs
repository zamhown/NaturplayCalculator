using System.Linq;
using NaturplayMath.Calculation;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

public class ParserBranchTests
{
    [Theory]
    [InlineData("1[a\\]b]+2", "3")]
    [InlineData("1[\\\\]+[(((]2", "3")]
    [InlineData("+3", "3")]
    [InlineData("6×2÷3−1", "3")]
    [InlineData("1e5+1e+5+2e-1", "1000001/5")]
    [InlineData("1e", "e")]
    [InlineData("1e+", "")]
    [InlineData("2ex", "")]
    [InlineData("1ez", "ez")]
    [InlineData("☺+1", "1")]
    public void NaturplayLexicalForms(string input, string expected)
    {
        if (expected.Length == 0) { Assert.Equal(MathErrorCode.InvalidSyntax, Assert.ThrowsAny<MathException>(() => Exact(input)).Code); return; }
        Assert.Equal(expected, Exact(input).Text);
    }

    [Theory]
    [InlineData("(1,2,,3,,4,5)", MathErrorCode.InvalidSyntax)]
    [InlineData("(1,2", MathErrorCode.InvalidSyntax)]
    [InlineData("(1,2,,3)", MathErrorCode.InvalidSyntax)]
    [InlineData("[abc\\", MathErrorCode.InvalidSyntax)]
    [InlineData("[abc", MathErrorCode.InvalidSyntax)]
    [InlineData(".", MathErrorCode.InvalidSyntax)]
    public void NaturplayStructureErrors(string input, MathErrorCode code) => Assert.Equal(code, Assert.ThrowsAny<MathException>(() => Exact(input)).Code);

    [Fact]
    public void NaturplayLimits()
    {
        Assert.Throws<CalculationBudgetExceededException>(() => Exact(new string('1', 4097)));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact(new string('(', 49) + "1" + new string(')', 49)));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact(new string('-', 120) + "1"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("(" + string.Join(",,", Enumerable.Repeat("1", 33)) + ")"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("(" + string.Join(",", Enumerable.Repeat("1", 33)) + ")"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact(new string('{', 300) + "1" + new string('}', 300), syntax: InputSyntax.Tex));
    }

    [Theory]
    [InlineData(@"2{3}+2[3]+2|x|+x2", "6+6+2Abs(x)+2x")]
    [InlineData(@"\sin x\operatorname{arsh} x", "sin(x)arsh(x)")]
    [InlineData(@"\frac\pi 2", "π/2")]
    [InlineData(@"x^{y}+x^{\alpha}", "x^y+x^α")]
    [InlineData(@"\mathrm{T}+\mathrm{C}", "T+C")]
    [InlineData(@"\left|x\right\rvert+\left\lvert y\right|", "Abs(x)+Abs(y)")]
    [InlineData(@"\sin^{-2} x+\ln^{-1} x", "sin(x)^-2+ln(x)^-1")]
    [InlineData(@"\sin[x]", "sin(x)")]
    [InlineData(@"\operatorname{rank}\begin{pmatrix}\mathrm{Z}&1\end{pmatrix}", "rank((Z,1))")]
    [InlineData(@"5!+3−1", "5!+2")]
    [InlineData(@"2x+2(3)+x(2)+|x|(2)+x^{y+1}+\sin^{-x} y", "2x+6+2x+2Abs(x)+x^(y+1)+sin(y)^(-x)")]
    [InlineData(@"3!", "6")]
    [InlineData(@"x^{T}+x^{\top}+x^{\intercal}+x^{\mathrm{T}}", "4x")]
    [InlineData(@"x^{\mathrm{y}}+x^{\mathrm{T}+1}", "x^y+x^(T+1)")]
    public void TexForms(string tex, string linear) => Assert.Equal(Exact(linear).Value, Exact(tex, syntax: InputSyntax.Tex).Value);
}

public class ParserRejectionTests
{
    [Fact]
    public void MismatchedFencesAreRejected()
    {
        Assert.Equal(MathErrorCode.InvalidSyntax, Assert.ThrowsAny<MathException>(() => Exact(@"\left| x \right)", syntax: InputSyntax.Tex)).Code);
        Assert.Equal(MathErrorCode.InvalidSyntax, Assert.ThrowsAny<MathException>(() => Exact(@"x^{", syntax: InputSyntax.Tex)).Code);
    }

    [Theory]
    [InlineData("l*n", "l*n")]
    [InlineData("p*i", "ip")]
    [InlineData("a*b*s", "ab*s")]
    [InlineData("e*x*p", "epx")]
    public void JuxtaposedLettersNeverSpellAName(string input, string expected)
    {
        Assert.Equal(expected, Exact(input).Text);
        Assert.Equal(Exact(input).Value, Exact(expected).Value);
    }

    [Fact]
    public void UnevaluatedAnswerStaysReadableInSteps()
    {
        var result = MathEngine.Evaluate("(1+2)+Ans x", new() { Mode = CalculationMode.Symbolic, MaxSteps = 1 });
        Assert.Equal("3+Ansx", result.Steps[0].Text);
        Assert.Equal(Exact("3+Ans*x").Value, Exact(result.Steps[0].Text).Value);
        Assert.False(Exact("log(2,b)").Value.Scalar.IsRealValued);
    }
}
