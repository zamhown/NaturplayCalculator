using System.Linq;
using NaturplayMath.Calculation;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

/// <summary>Exact special values and identities, each a textbook fact for principal branches.</summary>
public class FunctionRuleTests
{
    [Theory]
    [InlineData("ln(2e)", "ln(2e)")]
    [InlineData("ln(e*pi)", "ln(πe)")]
    [InlineData("sqrt(0)", "0")]
    [InlineData("sqrt(3-4i)", "2-i")]
    [InlineData("sqrt(x+1)", "√(x+1)")]
    [InlineData("sqrt(pi^2)", "π")]
    [InlineData("sqrt(x^4)", "x^2")]
    [InlineData("sqrt(x^6)", "x^2Abs(x)")]
    [InlineData("sqrt(x^3)", "Abs(x)√x")]
    [InlineData("sqrt(Abs(sqrt(x))^2)", "Abs(√x)")]
    [InlineData("Abs(-x-1)", "Abs(x+1)")]
    [InlineData("Abs(pi*x)", "πAbs(x)")]
    [InlineData("Abs(x^2)", "x^2")]
    [InlineData("Abs(x^3)", "x^2Abs(x)")]
    [InlineData("Abs(sqrt(x))", "Abs(√x)")]
    [InlineData("Abs(i*x)", "Abs(x)")]
    [InlineData("Abs(Abs(x)*y)", "Abs(x)Abs(y)")]
    [InlineData("ln(-2i)", "(2ln(2)-iπ)/2")]
    [InlineData("ln(2i)", "(2ln(2)+iπ)/2")]
    [InlineData("ln(e^x)", "x")]
    [InlineData("ln(e^(i*x))", "ln(e^(ix))")]
    [InlineData("ln((e^x)^2)", "ln((e^x)^2)")]
    [InlineData("log(x,10)", "lg(x)")]
    [InlineData("log(1,2)", "0")]
    [InlineData("log(1/8,2)", "-3")]
    [InlineData("log(8,1/2)", "-3")]
    [InlineData("log(1/8,1/2)", "3")]
    [InlineData("log(3,2)", "log(3,2)")]
    [InlineData("8 yroot -3", "1/2")]
    [InlineData("8 yroot 3", "2")]
    [InlineData("2 yroot 3", "2^(1/3)")]
    [InlineData("x yroot 1", "x")]
    [InlineData("0^(1/2)+0^(3/2)", "0")]
    [InlineData("1^x", "1")]
    [InlineData("0^(x+i)", "0^(x+i)")]
    [InlineData("sin(0)+cos(0)", "1")]
    [InlineData("sin(arcsin(x))+cos(arccos(x))+tan(arctan(x))", "3x")]
    [InlineData("sin(arccos(x))", "sin(arccos(x))")]
    [InlineData("sin(2x)", "sin(2x)")]
    [InlineData("arcsin(-1/2)", "-π/6")]
    [InlineData("arccos(-1/2)", "2π/3")]
    [InlineData("arctan(-1)", "-π/4")]
    [InlineData("sinh(0)+tanh(0)+arsh(0)+arth(0)+cosh(0)+arch(1)", "1")]
    [InlineData("arch(0)", "arch(0)")]
    [InlineData("cosh(1)", "cosh(1)")]
    [InlineData("(-1)!!", "1")]
    [InlineData("n nPr 2", "n nPr 2")]
    [InlineData("re(x)+im(x)", "x")]
    [InlineData("re(sqrt(x))", "re(√x)")]
    [InlineData("im(sqrt(x))", "im(√x)")]
    [InlineData("arg(2)+arg(-2)+arg(-3i)", "π/2")]
    [InlineData("arg(1+i)", "arg(1+i)")]
    [InlineData("arg(pi)", "arg(π)")]
    public void ExactRules(string input, string expected) => Assert.Equal(expected, Exact(input).Text);

    [Theory]
    [InlineData("ln(x+i)", "x+i ≠ 0")]
    [InlineData("log(x,b)", "b > 0")]
    [InlineData("log(x,b)", "b-1 ≠ 0")]
    [InlineData("0^x", "x > 0")]
    [InlineData("arg(x)", "x ≠ 0")]
    public void SymbolicDomains(string input, string condition) => Assert.Contains(condition, Exact(input).Conditions);

    [Theory]
    [InlineData("arcsin(x+i)")]
    [InlineData("arctan(x)")]
    [InlineData("sinh(x)")]
    [InlineData("arch(x+i)")]
    [InlineData("arg(x+i)")]
    public void NoRealDomainIsImposedWhereNoneExists(string input) => Assert.Empty(Exact(input).Conditions);

    [Theory]
    [InlineData("lg(0)", MathErrorCode.Undefined)]
    [InlineData("log(x,0)", MathErrorCode.Undefined)]
    [InlineData("log(x,1)", MathErrorCode.DivisionByZero)]
    [InlineData("log(0,2)", MathErrorCode.Undefined)]
    [InlineData("(-1)!", MathErrorCode.IntegerRequired)]
    [InlineData("(-2)!!", MathErrorCode.IntegerRequired)]
    [InlineData("pi!", MathErrorCode.IntegerRequired)]
    [InlineData("(1/2)!", MathErrorCode.IntegerRequired)]
    [InlineData("3 nCr pi", MathErrorCode.IntegerRequired)]
    [InlineData("3 nCr 1.5", MathErrorCode.IntegerRequired)]
    [InlineData("3 nCr -1", MathErrorCode.IntegerRequired)]
    [InlineData("1.5 nCr 1", MathErrorCode.IntegerRequired)]
    [InlineData("pi nCr 1", MathErrorCode.IntegerRequired)]
    [InlineData("100000 nCr 50000", MathErrorCode.CalculationLimit)]
    [InlineData("(1+i) mod 2", MathErrorCode.RealRequired)]
    [InlineData("2 mod (1+i)", MathErrorCode.RealRequired)]
    [InlineData("arg(0)", MathErrorCode.Undefined)]
    public void InvalidArguments(string input, MathErrorCode code) => Assert.Equal(code, Assert.ThrowsAny<MathException>(() => Exact(input)).Code);

    [Fact]
    public void EquivalentFormsShareOneNormalForm()
    {
        Assert.Equal(Exact("sqrt(2)*sqrt(x+1)").Value, Exact("sqrt(2x+2)").Value);
        Assert.Equal(Exact("cos(x)").Value.Scalar, Exact("cos(arccos(cos(x)))").Value.Scalar);
    }
}
