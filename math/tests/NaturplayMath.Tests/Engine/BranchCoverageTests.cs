using System;
using NaturplayMath.Calculation;
using NaturplayMath.Formatting;
using NaturplayMath.Numbers;
using NaturplayMath.Numerics;
using NaturplayMath.Symbolics;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

public class BranchCoverageTests
{
    [Theory]
    [InlineData("e^x", "e^x")]
    [InlineData("2^x", "2^x")]
    [InlineData("x yroot 3", "x yroot 3")]
    [InlineData("x^(1/3)", "x^(1/3)")]
    [InlineData("floor(x)+ceil(x)", "ceil(x)+floor(x)")]
    [InlineData("log(x,2)", "log(x,2)")]
    [InlineData("lg(2)+lg(x)", "lg(x)+lg(2)")]
    [InlineData("arg(3i)", "π/2")]
    [InlineData("sin(pi/12)", "(√6-√2)/4")]
    [InlineData("sin(5pi/12)", "(√2+√6)/4")]
    [InlineData("sqrt(x)^2", "x")]
    [InlineData("Abs(x)^2", "x^2")]
    [InlineData("(x^2-1)/(x^2+2x+1)", "(x-1)/(x+1)")]
    [InlineData("2^100000/2^99999", "2")]
    [InlineData("x^2z+x^2y", "x^2y+x^2z")]
    [InlineData("det((a,b,c,,d,f,g,,h,j,k))", "afk-agj-bdk+bgh+cdj-cfh")]
    [InlineData("(0,1,,1,0)^-1", "(0,1,,1,0)")]
    [InlineData("rank(5)+rank(0)", "1")]
    [InlineData("rank(x)", "rank(x)")]
    public void ExactFormsAndTheirRoundTrips(string input, string expected)
    {
        var result = Exact(input);
        Assert.Equal(expected, result.Text);
        Assert.Equal(result.Value.WithoutConditionsForTest(), Exact(result.Code).Value.WithoutConditionsForTest());
        Assert.Equal(result.Value.WithoutConditionsForTest(), Exact(result.Tex, syntax: InputSyntax.Tex).Value.WithoutConditionsForTest());
    }

    [Fact]
    public void AnswerConditionsAreRequiredAgain()
    {
        MathResult With(Condition condition) => Exact("Ans", ans: MathValue.From(Scalar.One, [condition]));
        Assert.Equal(MathErrorCode.DivisionByZero, Assert.Throws<MathDomainException>(() => With(Condition.NonZero(Scalar.Zero))).Code);
        Assert.Empty(With(Condition.NonZero(Scalar.One)).Conditions);
        Assert.Single(With(Condition.NonZero(Exact("sqrt(ln(2)+ln(3)-ln(6))").Value.Scalar)).Conditions);
    }

    [Fact]
    public void InternalInvariantsAreExplicit()
    {
        var algebra = new ValueAlgebra(ComputationContext.Default.Start());
        Assert.Throws<InvalidOperationException>(() => algebra.Binary("?", MathValue.From(Scalar.One), MathValue.From(Scalar.One)));
        Assert.Throws<InvalidOperationException>(() => algebra.Function("?", Scalar.One));
        var monomial = Exact("x^2y").Value.Scalar.Numerator.Leading.Monomial;
        Assert.Equal(0, Monomial.Compare(monomial, monomial));
        Assert.Equal(MathErrorCode.MatrixNotSupported, Assert.Throws<MathDomainException>(() => Exact("(1,2) mod 2")).Code);
    }

    [Fact]
    public void NumericRefinementAndDirectEnclosures()
    {
        Assert.Equal("3.14159265358979323846264338328", Numeric("pi", digits: 30).Text);
        Assert.Equal("3.14159265358979323846264338327950288419716939937510582097494", Numeric("pi", digits: 60).Text);
        Assert.Throws<InsufficientPrecisionException>(() => MathEngine.Evaluate("pi", new() { Format = new(60, maxRefinements: 1) }));
        Assert.Equal("1.97007111401705E434", Numeric("e^1000").Text);
        Assert.Equal(Math.Log10(Math.PI).ToString("G15", System.Globalization.CultureInfo.InvariantCulture), Numeric("lg(pi)").Text);
        Assert.Throws<InsufficientPrecisionException>(() => MathEngine.Evaluate("(sin(1)^2+cos(1)^2-1) yroot 3", new() { Format = new(15, maxRefinements: 3) }));
        Assert.Throws<ArgumentNullException>(() => ScalarEvaluator.Evaluate(null!, Rational.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScalarEvaluator.Evaluate(Scalar.Pi, Rational.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScalarEvaluator.Evaluate(Scalar.Pi, Rational.One, 0));
        Assert.Throws<UnboundSymbolException>(() => ScalarEvaluator.Evaluate(Scalar.Symbol("x"), Rational.One));
        var pi = ScalarEvaluator.Evaluate(Scalar.Pi, new Rational(1, 1000));
        Assert.True(pi.Real.Lower <= new Rational(31415927, 10000000) && pi.Real.Upper >= new Rational(31415926, 10000000) && pi.Real.Upper - pi.Real.Lower <= new Rational(1, 1000) && pi.Imaginary is null);
        Assert.Equal(new Rational(3), ScalarEvaluator.Evaluate(Scalar.FromInteger(3), Rational.One).Real.Lower);
    }

    [Theory]
    [InlineData(@"{1+2}\times 3", "9", InputSyntax.Tex)]
    [InlineData("2+3", "5", InputSyntax.Naturplay)]
    public void GroupsParseInBothSyntaxes(string input, string expected, InputSyntax syntax) => Assert.Equal(expected, Exact(input, syntax: syntax).Text);

    [Theory]
    [InlineData("1)", 1, 1)]
    [InlineData("#", 0, 1)]
    public void NaturplaySyntaxErrorsPointAtTheToken(string input, int start, int length)
    {
        var error = Assert.Throws<MathException>(() => Exact(input));
        Assert.Equal((MathErrorCode.InvalidSyntax, start, length), (error.Code, error.SourceStart, error.SourceLength));
    }
}
