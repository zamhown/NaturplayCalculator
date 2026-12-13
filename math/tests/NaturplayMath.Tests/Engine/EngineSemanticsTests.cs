using System;
using System.Collections.Generic;
using NaturplayMath.Calculation;
using NaturplayMath.Formatting;
using NaturplayMath.Symbolics;
using Xunit;

namespace NaturplayMath.Tests.Engine;

/// <summary>Ground truth: the calculator's documented exact results, mathematical identities and IEEE double references.</summary>
public class EngineSemanticsTests
{
    internal static MathResult Exact(string input, bool radians = true, InputSyntax syntax = InputSyntax.Naturplay, MathValue? ans = null)
        => MathEngine.Evaluate(input, new() { Mode = CalculationMode.Symbolic, Syntax = syntax, AngleUnit = radians ? AngleUnit.Radians : AngleUnit.Degrees, PreviousAnswer = ans });
    internal static MathResult Numeric(string input, bool radians = true, InputSyntax syntax = InputSyntax.Naturplay, int digits = 15, MathValue? ans = null)
        => MathEngine.Evaluate(input, new() { Syntax = syntax, AngleUnit = radians ? AngleUnit.Radians : AngleUnit.Degrees, Format = new(digits), PreviousAnswer = ans });

    [Theory]
    [InlineData("1/2", "1/2")]
    [InlineData("2/4", "1/2")]
    [InlineData("1/3+1/6", "1/2")]
    [InlineData("0.1+0.2", "3/10")]
    [InlineData("9007199254740993+1", "9007199254740994")]
    [InlineData("1E-20", "1/100000000000000000000")]
    [InlineData("sqrt(8)", "2√2")]
    [InlineData("sqrt(18)+sqrt(8)", "5√2")]
    [InlineData("sqrt(2)*sqrt(8)", "4")]
    [InlineData("sqrt(2)*sqrt(3)", "√6")]
    [InlineData("sqrt(4/9)", "2/3")]
    [InlineData("sqrt(1/2)", "√2/2")]
    [InlineData("1/sqrt(2)", "√2/2")]
    [InlineData("sqrt(2)/sqrt(8)", "1/2")]
    [InlineData("1/(1+sqrt(2))", "√2-1")]
    [InlineData("1/(sqrt(2)+sqrt(3))", "√3-√2")]
    [InlineData("sqrt(-8)", "2i√2")]
    [InlineData("i^-1", "-i")]
    [InlineData("i^4", "1")]
    [InlineData("(1+2i)(3-i)", "5+5i")]
    [InlineData("2^3^2", "512")]
    [InlineData("(-8)yroot3", "-2")]
    [InlineData("a+a", "2a")]
    [InlineData("a-a", "0")]
    [InlineData("(a+b)c+bc", "ac+2bc")]
    [InlineData("(a+b)^2", "a^2+2ab+b^2")]
    [InlineData("x/2+x/3", "5x/6")]
    [InlineData("a/b-a/b", "0")]
    [InlineData("(x^2-1)/(x-1)", "x+1")]
    [InlineData("(a^2-b^2)/(a-b)", "a+b")]
    [InlineData("x*x/x", "x")]
    [InlineData("sqrt(x^2)", "Abs(x)")]
    [InlineData("sqrt(12)*x+sqrt(3)*x", "3x√3")]
    [InlineData("sin(pi/6)", "1/2")]
    [InlineData("cos(pi/4)", "√2/2")]
    [InlineData("tan(pi/6)", "√3/3")]
    [InlineData("ln(e)", "1")]
    [InlineData("lg(1000)", "3")]
    [InlineData("D(1,2,3)", "2/3")]
    [InlineData("50nCr25", "126410606437752")]
    [InlineData("(1,2,,3,4)^-1", "(-2,1,,3/2,-1/2)")]
    [InlineData("Abs(a,b,,c,d)", "ad-bc")]
    [InlineData("(a,b,,c,d)^T", "(a,c,,b,d)")]
    [InlineData("1/x+1/y", "(x+y)/xy")]
    [InlineData("sin(x)^2+cos(x)^2", "cos(x)^2+sin(x)^2")]
    [InlineData("e^(i*pi)", "-1")]
    [InlineData("(-8)^(1/3)", "1+i√3")]
    [InlineData("sqrt(i)", "(√2+i√2)/2")]
    [InlineData("Abs(3+4i)", "5")]
    [InlineData("0^0", "1")]
    [InlineData("ln(-1)", "iπ")]
    [InlineData("arcsin(1/2)", "π/6")]
    [InlineData("arctan(sqrt(3))", "π/3")]
    [InlineData("exp(ln(x))", "x")]
    [InlineData("log(8,2)", "3")]
    [InlineData("log(2,8)", "1/3")]
    [InlineData("det((1,2,,3,4))", "-2")]
    [InlineData("conj(3+4i)", "3-4i")]
    [InlineData("re(3+4i)+im(3+4i)", "7")]
    [InlineData("arg(-1)", "π")]
    [InlineData("floor(-2.5)+ceil(2.5)", "0")]
    [InlineData("(-5)!!", "1/3")]
    [InlineData("5.5 mod 2", "3/2")]
    [InlineData("-7 mod 3", "-1")]
    public void SymbolicModeMatchesTheCalculatorsExactResults(string input, string expected)
    {
        var result = Exact(input);
        Assert.Equal(expected, result.Text);
        Assert.Equal(result.Value, Exact(result.Code).Value.WithConditions(result.Value.Conditions));
        Assert.Equal(result.Value.WithoutConditionsForTest(), Exact(result.Tex, syntax: InputSyntax.Tex).Value.WithoutConditionsForTest());
    }

    [Theory]
    [InlineData("a/a", "1", "a ≠ 0")]
    [InlineData("(x^2-1)/(x-1)", "x+1", "x-1 ≠ 0")]
    [InlineData("ln(x)", "ln(x)", "x > 0")]
    [InlineData("arccos(x)", "arccos(x)", "-1 ≤ x ≤ 1")]
    [InlineData("arch(x)", "arch(x)", "x ≥ 1")]
    [InlineData("arth(x)", "arth(x)", "-1 < x < 1")]
    [InlineData("tan(x)", "tan(x)", "cos(x) ≠ 0")]
    [InlineData("x!", "x!", "x ∈ ℤ≥0")]
    [InlineData("n!!", "n!!", "n ∈ {−1, −3, …} ∪ ℤ≥0")]
    [InlineData("n nCr 2", "n nCr 2", "0 ≤ 2 ≤ n")]
    [InlineData("(1,a,,b,1)^-1", "(-1/(ab-1),a/(ab-1),,b/(ab-1),-1/(ab-1))", "ab-1 ≠ 0")]
    public void RealVariablesKeepTheirDomainConditions(string input, string expected, string condition)
    {
        var result = Exact(input);
        Assert.Equal(expected, result.Text);
        Assert.Contains(condition, result.Conditions);
    }

    [Theory]
    [InlineData("1/0", MathErrorCode.DivisionByZero, 2, 1)]
    [InlineData("a/(b-b)", MathErrorCode.DivisionByZero, 2, 5)]
    [InlineData("tan(pi/2)", MathErrorCode.DivisionByZero, 3, 6)]
    [InlineData("ln(0)", MathErrorCode.Undefined, 2, 3)]
    [InlineData("arth(1)", MathErrorCode.Undefined, 4, 3)]
    [InlineData("0.5!", MathErrorCode.IntegerRequired, 0, 3)]
    [InlineData("3 nCr 5", MathErrorCode.IntegerRequired, 0, 7)]
    [InlineData("(1,2,,2,4)^-1", MathErrorCode.SingularMatrix, 0, 13)]
    [InlineData("2/(1,2,,3,4)", MathErrorCode.DivisionByMatrix, 2, 10)]
    [InlineData("(1,2)/(1,2)", MathErrorCode.MatrixDivision, 6, 5)]
    [InlineData("(1,2)+1", MathErrorCode.MatrixNotSquare, 0, 7)]
    [InlineData("(1,2)+(1,2,,3,4)", MathErrorCode.MatrixDimensionMismatch, 0, 16)]
    [InlineData("(1,2)(1,2)", MathErrorCode.MatrixProductMismatch, 0, 10)]
    [InlineData("(1,2,,3,4)^0.5", MathErrorCode.InvalidMatrixExponent, 0, 14)]
    [InlineData("2^(1,2)", MathErrorCode.InvalidMatrixExponent, 0, 7)]
    [InlineData("sin(1,2)", MathErrorCode.MatrixNotSupported, 3, 5)]
    [InlineData("Cov(1,2,3)", MathErrorCode.InvalidStatisticsData, 3, 7)]
    [InlineData("floor(i)", MathErrorCode.RealRequired, 5, 3)]
    [InlineData("3+", MathErrorCode.InvalidSyntax, 2, 0)]
    [InlineData("1.2.3", MathErrorCode.InvalidSyntax, 3, 1)]
    [InlineData("?+1", MathErrorCode.InvalidSyntax, 0, 1)]
    public void ErrorsCarryCodesAndTheOffendingSpan(string input, MathErrorCode code, int start, int length)
    {
        var error = Assert.ThrowsAny<MathException>(() => Exact(input));
        Assert.Equal((code, start, length), (error.Code, error.SourceStart, error.SourceLength));
    }

    [Theory]
    [InlineData("(1,2,,3,4)+1", "(2,2,,3,5)")]
    [InlineData("5-(1,2,,3,4)", "(4,-2,,-3,1)")]
    [InlineData("(1,2)(3,,4)", "11")]
    [InlineData("(2,)", "(2,)")]
    [InlineData("(2,)^2", "4")]
    [InlineData("(2,)^-2", "1/4")]
    [InlineData("(2,)^1", "(2,)")]
    [InlineData("(2,)^-1", "(1/2,)")]
    [InlineData("rank(1,2,,2,4)", "1")]
    [InlineData("rank((1,2,,2,4))", "1")]
    [InlineData("Cov(1,2,3,,2,4,7)", "5/3")]
    [InlineData("rho(1,2,3,,2,4,7)", "5√57/38")]
    [InlineData("ρ(1,2,3,,2,4,7)", "5√57/38")]
    [InlineData("E(1,i)", "(1+i)/2")]
    [InlineData("D(1,i)", "1/2")]
    [InlineData("E(5)+D(5)", "5")]
    [InlineData("(1,2,,3,4)/2", "(1/2,1,,3/2,2)")]
    [InlineData("((1,2,,3,4))^2", "(7,10,,15,22)")]
    public void CalculatorMatrixAndStatisticsConventions(string input, string expected) => Assert.Equal(expected, Exact(input).Text);

    [Theory]
    [InlineData("1+2*3", "7")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("1/3", "0.333333333333333")]
    [InlineData("2/3", "0.666666666666667")]
    [InlineData("sin(30)", "0.5", false)]
    [InlineData("sin(1)", "0.841470984807897")]
    [InlineData("sin(10^22)", "-0.852200849767189")]
    [InlineData("e^pi", "23.1406926327793")]
    [InlineData("ln(e)", "1")]
    [InlineData("arcsin(0.5)", "30", false)]
    [InlineData("1e-20", "1E-20")]
    [InlineData("2^100000", "9.99002093014385E30102")]
    [InlineData("1.000001^100000", "1.10517086281714")]
    [InlineData("(1+1/1000000)^1000000", "2.71828046931938")]
    [InlineData("171!", "1.24101807021767E309")]
    [InlineData("i^i", "0.207879576350762")]
    [InlineData("ln(-1)", "3.14159265358979i")]
    [InlineData("arcsin(2)", "1.5707963267949-1.31695789692482i")]
    [InlineData("arch(0.5)", "1.0471975511966i")]
    [InlineData("(1+2i)^(3-i)", "-27.4363819916061+19.7893103650107i")]
    [InlineData("e^(i)", "0.54030230586814+0.841470984807897i")]
    [InlineData("(1,2,,3,4)^-1", "(-2,1,,1.5,-0.5)")]
    [InlineData("100000", "100000")]
    [InlineData("123456789012345678", "1.23456789012346E17")]
    [InlineData("0.00001234", "0.00001234")]
    [InlineData("0.000001234", "1.234E-6")]
    public void NumericModeCertifiesSignificantDigits(string input, string expected, bool radians = true) => Assert.Equal(expected, Numeric(input, radians).Text);

    [Fact]
    public void NumericModeRequiresValuesButUsesExactAns()
    {
        var error = Assert.Throws<UnboundSymbolException>(() => Numeric("a+1"));
        Assert.Equal((MathErrorCode.UnboundVariable, "a", 0, 1), (error.Code, error.Argument, error.SourceStart, error.SourceLength));
        var third = Exact("1/3").Value;
        Assert.Equal("1", Numeric("Ans*3", ans: third).Text);
        Assert.Equal("1", Exact("Ans*3", ans: third).Text);
        var degrees = Exact("sin(10)", false).Value;
        Assert.Equal(Math.Sin(Math.PI / 18).ToString("G15", System.Globalization.CultureInfo.InvariantCulture), Numeric("Ans", ans: degrees).Text);
        Assert.Throws<UnboundSymbolException>(() => Numeric("Ans", ans: Exact("x+1").Value));
        var conditioned = Exact("ln(x)").Value;
        Assert.Contains("x > 0", Exact("Ans+1", ans: conditioned).Conditions);
        Assert.Equal("ac+2bc", Exact("(a+b)c+bc [comment: variable demo]").Text);
        Assert.Equal(["comment: variable demo"], Exact("(a+b)c+bc [comment: variable demo]").Comments);
        Assert.Equal("6", MathEngine.Evaluate("x+1", new() { Variables = new Dictionary<string, MathValue> { ["x"] = Exact("5").Value } }).Text);
    }

    [Fact]
    public void ExactSizeIsBoundedWithoutLosingTheValue()
    {
        Assert.Equal("2^1000000000", Exact("2^1000000000").Text);
        Assert.Equal("10^99999999", Exact("1E99999999").Text);
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("(a+b+c+d+f+g+h+j)^20"));
        Assert.Throws<CalculationBudgetExceededException>(() => Numeric("2^1000000000"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("100000!"));
        Assert.Throws<OperationCanceledException>(() => MathEngine.Evaluate("(a+b)^2", new() { Mode = CalculationMode.Symbolic }, new ComputationContext(new System.Threading.CancellationToken(true))));
    }
}

internal static class ValueTestExtensions
{
    internal static MathValue WithoutConditionsForTest(this MathValue value) => value.IsMatrix
        ? MathValue.FromMatrix(ToArray(value)) : MathValue.From(value.Scalar);
    private static Scalar[,] ToArray(MathValue value)
    {
        var result = new Scalar[value.Rows, value.Columns];
        for (int r = 0; r < value.Rows; r++) for (int c = 0; c < value.Columns; c++) result[r, c] = value[r, c];
        return result;
    }
}
