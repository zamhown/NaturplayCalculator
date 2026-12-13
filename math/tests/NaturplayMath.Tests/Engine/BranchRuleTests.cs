using System;
using System.Linq;
using System.Numerics;
using NaturplayMath.Calculation;
using NaturplayMath.Numbers;
using NaturplayMath.Numerics;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

public class BranchRuleTests
{
    [Theory]
    [InlineData("ln(1/x)", "ln(1/x)")]
    [InlineData("sin(1/x)", "sin(1/x)")]
    [InlineData("sqrt(2)*sqrt(3)*sqrt(6)", "6")]
    [InlineData("(-2)^100000", "2^100000")]
    [InlineData("sqrt(2)^(10^9)", "2^500000000")]
    [InlineData("(Abs(x)+1)/(Abs(x)-1)", "(Abs(x)+1)/(Abs(x)-1)")]
    [InlineData("1/(1/x)", "x")]
    [InlineData("1/(2x)", "1/2x")]
    [InlineData("1/x^2", "1/x^2")]
    [InlineData("2*(1,2)", "(2,4)")]
    [InlineData("(1,2)*2", "(2,4)")]
    [InlineData("(1,2,,3,4)(1,,1)", "(3,,7)")]
    [InlineData("det(5)", "5")]
    [InlineData("det((0,1,,1,0))", "-1")]
    [InlineData("(sqrt(2),1,,1,sqrt(2))^-1", "(√2,-1,,-1,√2)")]
    [InlineData("(x,)^-1", "(1/x,)")]
    public void ExactRules(string input, string expected)
    {
        var result = Exact(input);
        Assert.Equal(expected, result.Text);
        Assert.All(result.Value.Conditions, c => Assert.False(c.Subject.IsConstant));
    }

    [Theory]
    [InlineData("x^2000000000*x^2000000000", MathErrorCode.CalculationLimit)]
    [InlineData("(a,a,,a,a)^-1", MathErrorCode.SingularMatrix)]
    [InlineData("(1,2,,3,4)^x", MathErrorCode.InvalidMatrixExponent)]
    [InlineData("(1,1,,0,1)^2000000", MathErrorCode.CalculationLimit)]
    [InlineData("((1,2),3)", MathErrorCode.MatrixNotSupported)]
    [InlineData("Cov(5)", MathErrorCode.InvalidStatisticsData)]
    public void Rejections(string input, MathErrorCode code) => Assert.Equal(code, Assert.ThrowsAny<MathException>(() => Exact(input)).Code);

    [Theory]
    [InlineData(1, 0, false, 2, false, true)]
    [InlineData(0, 0, true, null, false, true)]
    [InlineData(0, 0, false, null, false, false)]
    [InlineData(3, null, false, 2, true, false)]
    [InlineData(2, null, false, 2, true, true)]
    [InlineData(2, null, false, 2, false, false)]
    [InlineData(-1, 0, true, 2, true, false)]
    public void RangesAreDecidedExactly(int x, int? lower, bool lowerInclusive, int? upper, bool upperInclusive, bool expected)
    {
        Scalar? Bound(int? b) => b is int v ? Scalar.FromInteger(v) : null;
        Assert.Equal(expected, Condition.Range(Scalar.FromInteger(x), Bound(lower), lowerInclusive, Bound(upper), upperInclusive).Decide());
    }

    [Fact]
    public void DomainsAndEqualityContracts()
    {
        Assert.Equal(false, Condition.DoubleFactorialDomain(Scalar.FromRational(new Rational(1, 2))).Decide());
        Assert.Equal(true, Condition.DoubleFactorialDomain(Scalar.FromInteger(4)).Decide());
        Assert.False(Condition.NonZero(Scalar.One).Equals((object)"x"));
        Assert.False(MathValue.From(Scalar.One).Equals((object)"x"));
        Assert.False(Scalar.One.Equals((object)"x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathValue.From(Scalar.One)[1, 0]);
        foreach (var real in new[] { "Abs(sqrt(x))", "floor(x)", "ceil(x)", "x!", "x!!", "x nCr 2", "x nPr 2", "x mod 2", "rank((x,1))", "re(sqrt(x))", "im(sqrt(x))", "arg(x)",
            "x yroot 3", "e^x", "lg(x)", "log(x,2)", "arcsin(x)", "arccos(x)", "arch(x)", "arth(x)", "sin(x)" })
            Assert.True(Exact(real).Value.Scalar.IsRealValued, real);
        foreach (var complex in new[] { "sqrt(x)", "conj(sqrt(x))", "(x+i) yroot 3", "2^(x+i)", "x^x", "ln(x+i)", "sin(x+i)" })
            Assert.False(Exact(complex).Value.Scalar.IsRealValued, complex);
    }

    [Fact]
    public void ComplexAtomPowersAndExplicitContexts()
    {
        var expected = Complex.Pow(new Complex(1, 1), 2.0 / 3);
        var parts = Numeric("((1+i)^(1/3))^2").Approximation!.Cells[0];
        Assert.InRange(Math.Abs(double.Parse(parts.Real) - expected.Real), 0, 1e-14);
        Assert.InRange(Math.Abs(double.Parse(parts.Imaginary!) - expected.Imaginary), 0, 1e-14);
        Assert.Equal(Math.Sqrt(2 + Math.PI).ToString("G15", System.Globalization.CultureInfo.InvariantCulture), Numeric("conj(sqrt(2+pi))").Text);
        var i = ScalarEvaluator.Evaluate(Scalar.I, Rational.One, context: new ComputationContext());
        Assert.Equal((Rational.Zero, Rational.One), (i.Real.Lower, i.Imaginary!.Value.Lower));
        Assert.Equal(ExpressionParser.Parse("sqrt(8)").SimplifyRadicals(), ExpressionParser.Parse("sqrt(8)").SimplifyRadicals(new ComputationContext()));
    }
}

public class EngineBoundaryTests
{
    private static MathResult WithAnswerCondition(Condition condition) => Exact("Ans", ans: MathValue.From(Scalar.One, [condition]));
    private static Scalar S(string input) => Exact(input).Value.Scalar;

    [Fact]
    public void ConstantConditionDecisions()
    {
        Assert.Empty(WithAnswerCondition(Condition.NonZero(S("i*pi"))).Conditions);
        Assert.Empty(WithAnswerCondition(Condition.NonZero(S("e-pi"))).Conditions);
        Assert.Empty(WithAnswerCondition(Condition.NonZero(S("i*(e-pi)"))).Conditions);
        var unresolved = S("ln(2)+ln(3)-ln(6)");
        Assert.Single(WithAnswerCondition(Condition.Range(S("pi+i*(ln(2)+ln(3)-ln(6))"), Scalar.FromInteger(3), true, Scalar.FromInteger(4), true)).Conditions);
        Assert.Single(WithAnswerCondition(Condition.Range(Scalar.Pi, S("i+pi"), true, null, false)).Conditions);
        Assert.Single(WithAnswerCondition(Condition.Range(unresolved, Scalar.Zero, false, null, false)).Conditions);
        Assert.Single(WithAnswerCondition(Condition.NonNegativeInteger(Scalar.Pi)).Conditions);
    }

    [Fact]
    public void EntryPointDefaults()
    {
        Assert.Equal(SyntaxKind.Binary, MathEngine.Parse(@"\frac{1}{2}", InputSyntax.Tex).Root.Kind);
        Assert.Equal("0.5", MathEngine.Evaluate(MathEngine.Parse("1/2")).Text);
        Assert.Equal("0.5", MathEngine.Approximate(Exact("1/2").Value, null, new ComputationContext()).Text);
        Assert.Equal("(1,2)", Exact("(1,2)(1,0,,0,1)").Text);
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("(2x)^100000"));
        Assert.True(Exact("log(x,b)").Value.Scalar.IsRealValued);
        Assert.False(Exact("log(x,2+i)").Value.Scalar.IsRealValued);
    }

    [Fact]
    public void ComplexDigitsRefinePartsIndependently()
    {
        static NaturplayMath.Formatting.NumericNumber Cell(string input, int digits = 60) => Numeric(input, digits: digits).Approximation!.Cells[0];
        const string pi60 = "3.14159265358979323846264338327950288419716939937510582097494";
        Assert.Equal((pi60, "1"), (Cell("pi+i").Real, Cell("pi+i").Imaginary));
        Assert.Equal(("1", pi60), (Cell("1+i*pi").Real, Cell("1+i*pi").Imaginary));
        Assert.Equal(pi60, Cell("pi+i*e").Real);
        Assert.Equal(("0", null, true), (Cell("(ln(2)+ln(3)-ln(6))(1+i)", 3).Real, Cell("(ln(2)+ln(3)-ln(6))(1+i)", 3).Imaginary, Cell("(ln(2)+ln(3)-ln(6))(1+i)", 3).IsApproximate));
        Assert.Equal(("0", true), (Cell("ln(2)+ln(3)-ln(6)", 15).Real, Cell("ln(2)+ln(3)-ln(6)", 15).IsApproximate));
    }
}
