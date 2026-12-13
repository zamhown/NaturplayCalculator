using System;
using System.Globalization;
using System.Numerics;
using NaturplayMath.Calculation;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

/// <summary>Principal values checked against System.Numerics.Complex (an independent IEEE implementation).</summary>
public class NumericFunctionTests
{
    private static Complex Parse(string text)
    {
        static double D(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (!text.EndsWith('i')) return new(D(text), 0);
        var body = text[..^1];
        int split = Math.Max(body.LastIndexOf('+'), body.LastIndexOf('-'));
        while (split > 0 && body[split - 1] == 'E') split = Math.Max(body.LastIndexOf('+', split - 1), body.LastIndexOf('-', split - 1));
        string im = split <= 0 ? body : body[split..];
        double imaginary = im is "" or "+" ? 1 : im == "-" ? -1 : D(im);
        return new(split <= 0 ? 0 : D(body[..split]), imaginary);
    }
    public static TheoryData<string, Complex> Cases => new()
    {
        { "sqrt(-2)", Complex.Sqrt(-2) }, { "sqrt(-2+i)", Complex.Sqrt(new Complex(-2, 1)) }, { "(2+i) yroot 3", Complex.Pow(new Complex(2, 1), 1.0 / 3) },
        { "2^pi", Math.Pow(2, Math.PI) }, { "(-2)^pi", Complex.Pow(-2, Math.PI) }, { "(1+i)^(1+i)", Complex.Pow(new Complex(1, 1), new Complex(1, 1)) }, { "pi^i", Complex.Pow(Math.PI, Complex.ImaginaryOne) },
        { "ln(pi)", Math.Log(Math.PI) }, { "ln(-pi)", Complex.Log(-Math.PI) }, { "ln(1+i)", Complex.Log(new Complex(1, 1)) }, { "lg(-10)", Complex.Log10(-10) },
        { "log(3,2)", Math.Log(3) / Math.Log(2) }, { "log(-3,2)", Complex.Log(-3) / Math.Log(2) }, { "log(i,2)", Complex.Log(Complex.ImaginaryOne) / Math.Log(2) },
        { "sin(1+i)", Complex.Sin(new Complex(1, 1)) }, { "cos(1+i)", Complex.Cos(new Complex(1, 1)) }, { "tan(1+i)", Complex.Tan(new Complex(1, 1)) }, { "tan(1)", Math.Tan(1) }, { "sin(pi/7)", Math.Sin(Math.PI / 7) },
        { "arcsin(0.3)", Math.Asin(0.3) }, { "arcsin(-2)", new Complex(-Math.PI / 2, Math.Log(2 + Math.Sqrt(3))) }, { "arcsin(1+i)", Complex.Asin(new Complex(1, 1)) },
        { "arccos(0.3)", Math.Acos(0.3) }, { "arccos(2)", new Complex(0, Math.Log(2 + Math.Sqrt(3))) }, { "arctan(0.3)", Math.Atan(0.3) }, { "arctan(1+i)", Complex.Atan(new Complex(1, 1)) },
        { "sinh(1)", Math.Sinh(1) }, { "cosh(1)", Math.Cosh(1) }, { "tanh(1)", Math.Tanh(1) }, { "sinh(1+i)", Complex.Sinh(new Complex(1, 1)) }, { "cosh(1+i)", Complex.Cosh(new Complex(1, 1)) }, { "tanh(1+i)", Complex.Tanh(new Complex(1, 1)) },
        { "arsh(0.5)", Math.Asinh(0.5) }, { "arsh(1+i)", Complex.Log(new Complex(1, 1) + Complex.Sqrt(new Complex(1, 1) * new Complex(1, 1) + 1)) },
        { "arch(2)", Math.Acosh(2) }, { "arch(-2)", Complex.Log(new Complex(-2, 0) + Complex.Sqrt(-1) * Complex.Sqrt(-3)) }, { "arch(1+i)", Complex.Log(new Complex(1, 1) + Complex.Sqrt(new Complex(2, 1)) * Complex.Sqrt(new Complex(0, 1))) },
        { "arth(0.5)", Math.Atanh(0.5) }, { "arth(2)", (Complex.Log(3) - Complex.Log(-1)) / 2 }, { "arth(1+i)", (Complex.Log(new Complex(2, 1)) - Complex.Log(new Complex(0, -1))) / 2 },
        { "Abs(1+i*pi)", Math.Sqrt(1 + Math.PI * Math.PI) }, { "Abs(pi-4)", 4 - Math.PI }, { "floor(pi)+ceil(pi)+floor(-pi)", 3 + 4 - 4 },
        { "pi mod 2", Math.PI % 2 }, { "-pi mod 2", -Math.PI % 2 }, { "re(sqrt(1+2i))", Complex.Sqrt(new Complex(1, 2)).Real }, { "im(sqrt(1+2i))", Complex.Sqrt(new Complex(1, 2)).Imaginary },
        { "conj(sqrt(1+2i))", Complex.Conjugate(Complex.Sqrt(new Complex(1, 2))) }, { "arg(sqrt(1+2i))", Complex.Sqrt(new Complex(1, 2)).Phase }, { "arg(pi-4)+arg(pi)", Math.PI },
        { "rank((pi,1,,2pi,2))+rank((pi,1,,1,pi))", 3 }, { "rank((0,sqrt(2)))", 1 }, { "e^(1+i*pi/3)", Complex.Exp(new Complex(1, Math.PI / 3)) }, { "sqrt(pi)", Math.Sqrt(Math.PI) },
        { "(-pi) yroot 3", -Math.Cbrt(Math.PI) }, { "pi yroot 3", Math.Cbrt(Math.PI) }, { "0^(sqrt(2))", 0 }, { "x^(1/3)", 0 }
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void PrincipalValuesAgreeWithAnIndependentImplementation(string input, Complex expected)
    {
        if (input == "x^(1/3)") { Assert.Throws<UnboundSymbolException>(() => Numeric(input)); return; }
        var actual = Parse(Numeric(input).Text);
        double scale = Math.Max(1, expected.Magnitude);
        Assert.InRange(Complex.Abs(actual - expected) / scale, 0, 1e-13);
    }

    [Theory]
    [InlineData("floor(sqrt(2)+i)", MathErrorCode.RealRequired)]
    [InlineData("pi mod 0", MathErrorCode.DivisionByZero)]
    [InlineData("sqrt(ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("ln(ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("1/(ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("floor(ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("arg(ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("(ln(2)+ln(3)-ln(6)) yroot 3", MathErrorCode.InsufficientPrecision)]
    [InlineData("arcsin(1+ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("pi mod (ln(2)+ln(3)-ln(6))", MathErrorCode.InsufficientPrecision)]
    [InlineData("floor(sqrt(2)+i(ln(2)+ln(3)-ln(6)))", MathErrorCode.InsufficientPrecision)]
    [InlineData("rank((ln(2)+ln(3)-ln(6),))", MathErrorCode.InsufficientPrecision)]
    [InlineData("sqrt(2)^(10^9)", MathErrorCode.CalculationLimit)]
    public void UndecidableOrOutOfRangeNumericsFailWithoutGuessing(string input, MathErrorCode code)
        => Assert.Equal(code, Assert.ThrowsAny<MathException>(() => MathEngine.Evaluate(input, new() { Format = new(15, maxRefinements: 3) })).Code);

    [Fact]
    public void NegligibleParts()
    {
        var almostReal = Numeric("1+i(ln(2)+ln(3)-ln(6))", digits: 6);
        Assert.Equal(("1", null, true), (almostReal.Approximation!.Cells[0].Real, almostReal.Approximation.Cells[0].Imaginary, almostReal.Approximation.Cells[0].IsApproximate));
        var almostZero = MathEngine.Evaluate("ln(2)+ln(3)-ln(6)", new() { Format = new(3) });
        Assert.Equal(("0", true), (almostZero.Text, almostZero.Approximation!.Cells[0].IsApproximate));
        Assert.Equal("-2i", Numeric("-2i").Text);
        Assert.Equal("-i", Numeric("-i").Text);
        Assert.Equal("1-i", Numeric("1-i").Text);
        Assert.Equal("1-1.5i", Numeric("1-1.5i").Text);
        Assert.Equal("1-1.5*i", Numeric("1-1.5i").Code);
        Assert.Equal(@"1-1.5i", Numeric("1-1.5i").Tex);
        Assert.Equal(@"1.5\times 10^{-20}", Numeric("1.5E-20").Tex);
    }

    [Theory]
    [InlineData("2/3", RoundingMode.TowardZero, "0.666")]
    [InlineData("2/3", RoundingMode.Floor, "0.666")]
    [InlineData("-2/3", RoundingMode.Floor, "-0.667")]
    [InlineData("2/3", RoundingMode.Ceiling, "0.667")]
    [InlineData("0.1255", RoundingMode.NearestEven, "0.126")]
    [InlineData("0.1265", RoundingMode.NearestEven, "0.126")]
    [InlineData("0.1265", RoundingMode.NearestAwayFromZero, "0.127")]
    [InlineData("0.9999", RoundingMode.NearestAwayFromZero, "1")]
    [InlineData("123456", RoundingMode.NearestAwayFromZero, "123000")]
    [InlineData("1234567", RoundingMode.NearestAwayFromZero, "1.23E6")]
    [InlineData("0.0001234", RoundingMode.NearestAwayFromZero, "0.000123")]
    [InlineData("0.00001234", RoundingMode.NearestAwayFromZero, "1.23E-5")]
    public void DisplayRoundingAndNotation(string input, RoundingMode rounding, string expected)
        => Assert.Equal(expected, MathEngine.Evaluate(input, new() { Format = new(3, rounding, -4, 5) }).Text);
}
