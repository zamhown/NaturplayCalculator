using NaturplayMath.Calculation;
using NaturplayMath.Formatting;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

/// <summary>Every written form of an unevaluated parse tree must mean the same value as its source.</summary>
public class PresentationTests
{
    [Theory]
    [InlineData("(1E-20)^2")]
    [InlineData("-(-x)")]
    [InlineData("-(a+b)")]
    [InlineData("-(2*x)")]
    [InlineData("sqrt(1E5)+sqrt(x)+sqrt(2)+sqrt(x+1)")]
    [InlineData("x2+x(-2)+x2^3+x(a+b)+x(a mod b)+2*3")]
    [InlineData("a-(b+c)+(-b)")]
    [InlineData("(a+b)^2+(-a)^2+(ab)^2+(a/b)^2+(a^b)^c+(1E5)^2+(a mod b)^2+(a yroot 3)^2")]
    [InlineData("(a+b) mod c+a mod (-b)+a mod (2b)+a mod (b/c)+a mod (b+c)")]
    [InlineData("n nPr k+n nCr k")]
    [InlineData("Abs((1,2,,3,4))+Abs(x)")]
    [InlineData("conj(x+i)")]
    [InlineData("(x+1)^T+(-x)^T+(ab)^T+(a/b)^T+(a^b)^T+(a mod b)^T+x^T")]
    [InlineData("((1,2)^T)^T")]
    [InlineData("(a+b)!+(-a)!+(ab)!+(a/b)!+(a^b)!+(a mod b)!+(1E1)!+(n!)!+(n!!)!+n!!")]
    [InlineData("rho(1,2,3,,2,4,7)+Cov(1,2,3,,2,4,7)+E(1,2)+D(1,2)")]
    [InlineData("re(x)+im(x)+log(8,2)+arsh(x)+rank((1,2,,3,4))+det((1,2,,3,4))+floor(x)+ceil(x)+arg(x)+exp(x)+ln(x)+lg(x)")]
    [InlineData("sinrad(x)+cosrad(x)+tanrad(x)+arcsinrad(x)+arccosrad(x)+arctanrad(x)+sinh(x)+cosh(x)+tanh(x)")]
    [InlineData("(2/3)^100000")]
    [InlineData("log(x)+(x^T)!")]
    public void LinearAndTexFormsAgreeWithTheSource(string input)
    {
        var source = Exact(input).Value.WithoutConditionsForTest();
        var display = DisplayBuilder.Syntax(MathEngine.Parse(input).Root, _ => null);
        Assert.Equal(source, Exact(LinearWriter.Write(display, true)).Value.WithoutConditionsForTest());
        Assert.Equal(source, Exact(LinearWriter.Write(display, false)).Value.WithoutConditionsForTest());
        Assert.Equal(source, Exact(TexWriter.Write(display), syntax: InputSyntax.Tex).Value.WithoutConditionsForTest());
        var value = Exact(input);
        Assert.Equal(source, Exact(value.Code).Value.WithoutConditionsForTest());
        Assert.Equal(source, Exact(value.Tex, syntax: InputSyntax.Tex).Value.WithoutConditionsForTest());
    }

    [Theory]
    [InlineData("tan(x)", true)]
    [InlineData("arcsin(x)", true)]
    [InlineData("arccos(x)", true)]
    [InlineData("arctan(x)", true)]
    [InlineData("cos(x)", true)]
    [InlineData("sinh(x)", false)]
    public void AngleFunctionsAreDetected(string input, bool expected) => Assert.Equal(expected, MathFormatter.UsesAngleFunctions(Exact(input).Value));
}
