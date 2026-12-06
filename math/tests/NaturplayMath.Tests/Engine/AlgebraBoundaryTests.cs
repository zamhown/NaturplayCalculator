using System;
using NaturplayMath.Calculation;
using NaturplayMath.Symbolics;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

/// <summary>Normal-form rules and resource limits of the exact algebra.</summary>
public class AlgebraBoundaryTests
{
    private static MathResult Limited(string input, int bits = 1 << 16, int terms = 1024)
        => MathEngine.Evaluate(input, new() { Mode = CalculationMode.Symbolic }, new ComputationContext(exactBitLimit: bits, termLimit: terms));

    [Theory]
    [InlineData("Abs(x)^3", "x^2Abs(x)")]
    [InlineData("sqrt(x)^3", "x√x")]
    [InlineData("sqrt(2)*sqrt(8)+sqrt(2)*sqrt(3)", "√6+4")]
    [InlineData("sqrt(4294967311)", "√4294967311")]
    [InlineData("(-1)^3+(-1)^4+1^5", "1")]
    [InlineData("(-2)^100001/2^100001", "-1")]
    [InlineData("2^-100000*2^100000", "1")]
    [InlineData("(pi^2-1)/(pi^2+2pi+1)", "(π-1)/(π+1)")]
    [InlineData("(e^2-1)/(e^2+2*e+1)", "(e-1)/(e+1)")]
    [InlineData("(sin(x)^2-1)/(sin(x)^2+2sin(x)+1)", "(sin(x)-1)/(sin(x)+1)")]
    [InlineData("(x^70-1)/(x^70+2x^35+1)", "(x^70-1)/(x^70+2x^35+1)")]
    [InlineData("1/(Abs(x)+x)", "1/(Abs(x)+x)")]
    [InlineData("1/sqrt(1/x)", "1/√(1/x)")]
    [InlineData("2e+1", "20")]
    public void NormalFormsStayExact(string input, string expected) => Assert.Equal(expected, Exact(input).Text);

    [Fact]
    public void ResourceLimitsAreCalculationLimits()
    {
        Assert.Throws<CalculationBudgetExceededException>(() => Limited("123456789*987654321", bits: 16));
        Assert.Throws<CalculationBudgetExceededException>(() => Limited("(a+b+c)^5", terms: 4));
        Assert.Throws<CalculationBudgetExceededException>(() => Limited("(a+b+c)(d+f+g)", terms: 2));
        Assert.Throws<CalculationBudgetExceededException>(() => Limited("(x^5-1)/(x-1)", terms: 4));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("(x^1000000000)^3"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("2^(10^10)"));
        Assert.Throws<CalculationBudgetExceededException>(() => Exact("x^(10^10)"));
        var algebra = new ScalarAlgebra(ComputationContext.Default.Start());
        Assert.Equal(MathErrorCode.DivisionByZero, Assert.Throws<MathDomainException>(() => algebra.Pow(Scalar.Zero, -1)).Code);
        Assert.Equal(Scalar.Zero, algebra.Pow(Scalar.Zero, 2));
    }
}
