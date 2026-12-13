using NaturplayMath.Calculation;
using NaturplayMath.Symbolics;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

/// <summary>TeX input means the same mathematics as the equivalent Naturplay input.</summary>
public class TexSyntaxTests
{
    private static MathValue Tex(string input, bool radians = true) => Exact(input, radians, InputSyntax.Tex).Value.WithoutConditionsForTest();
    private static MathValue Linear(string input, bool radians = true) => Exact(input, radians).Value.WithoutConditionsForTest();

    [Theory]
    [InlineData(@"\frac{1}{2}+\dfrac{1}{3}-\tfrac{1}{6}", "1/2+1/3-1/6")]
    [InlineData(@"\cfrac{x}{y}", "x/y")]
    [InlineData(@"\binom{5}{2}+\dbinom{4}{2}+\tbinom{3}{1}", "5nCr2+4nCr2+3nCr1")]
    [InlineData(@"\mathrm{C}_{5}^{2}+C_{5}^{2}+\mathrm{A}_{5}^{2}+A_5^2+P_{5}^{2}+\mathrm{P}_{4}^{1}", "5nCr2+5nCr2+5nPr2+5nPr2+5nPr2+4nPr1")]
    [InlineData(@"\sqrt{8}+\sqrt[3]{-8}+\sqrt 4", "sqrt(8)+(-8)yroot3+2")]
    [InlineData(@"\left(1+2\right)\cdot 3+\left[1+2\right]\times 3+[1+2]3+(1+2)3", "36")]
    [InlineData(@"\left|-3\right|+|x|+\lvert y\rvert+\left\lvert z\right\rvert+|a||b|", "3+Abs(x)+Abs(y)+Abs(z)+Abs(a)Abs(b)")]
    [InlineData(@"\lfloor 2.5\rfloor+\left\lfloor 2.5\right\rfloor+\lceil 2.5\rceil+\left\lceil 2.5\right\rceil", "10")]
    [InlineData(@"\left\{ 1+2\right\}+\left. 3\right.", "6")]
    [InlineData(@"\begin{pmatrix}1&2\\3&4\end{pmatrix}+\begin{bmatrix}1&2\\3&4\\\end{bmatrix}", "(2,4,,6,8)")]
    [InlineData(@"\begin{matrix}1&2\end{matrix}+\begin{smallmatrix}1&2\end{smallmatrix}", "(2,4)")]
    [InlineData(@"\begin{vmatrix}1&2\\3&4\end{vmatrix}", "-2")]
    [InlineData(@"\operatorname{cov}\begin{pmatrix}\mathrm{X:}&1&2&3\\\mathrm{Y:}&2&4&7\end{pmatrix}", "Cov(1,2,3,,2,4,7)")]
    [InlineData(@"\operatorname{arsh}\left(1\right)+\operatorname{rank}\begin{pmatrix}1&2\\2&4\end{pmatrix}", "arsh(1)+1")]
    [InlineData(@"\mathrm{e}^{\mathrm{i}\pi}+\mathrm{x}+\mathit{y}+\mathbf{z}+\boldsymbol{w}+\mathnormal{v}", "-1+x+y+z+w+v")]
    [InlineData(@"\mathrm{Re}(3+4i)+\operatorname{Im}(3+4i)+\Re(1+2i)+\Im(1+2i)", "10")]
    [InlineData(@"\overline{3+4i}+\bar{z}", "3-4i+z")]
    [InlineData(@"\alpha+\beta\gamma+\pi+\Omega", "α+βγ+π+Ω")]
    [InlineData(@"\sin^2 x+\cos^{2} x", "sin(x)^2+cos(x)^2")]
    [InlineData(@"\sin^{-1}\left(\frac{1}{2}\right)+\cos^{-1} 1+\tanh^{-1} 0", "arcsin(1/2)")]
    [InlineData(@"\log_{2} 8+\log_2 4+\log 1000+\lg 100+\ln e+\exp 0", "12")]
    [InlineData(@"\det\begin{pmatrix}1&2\\3&4\end{pmatrix}+\arg(-1)", "-2+π")]
    [InlineData(@"\sin 2x\cos x", "sin(2x)cos(x)")]
    [InlineData(@"\sin\left(x\right)^{2}", "sin(x)^2")]
    [InlineData(@"\begin{pmatrix}1&2\end{pmatrix}^T+\begin{pmatrix}1&2\end{pmatrix}^{T}+\begin{pmatrix}1&2\end{pmatrix}^{\top}+\begin{pmatrix}1&2\end{pmatrix}^\top+\begin{pmatrix}1&2\end{pmatrix}^{\mathrm{T}}+\begin{pmatrix}1&2\end{pmatrix}^\intercal", "(6,,12)")]
    [InlineData(@"1\,+\;2\!\quad\qquad 3~", "7")]
    [InlineData(@"\displaystyle\frac{1}{2}+\bigl(1\bigr)+\Big(1\Big)", "5/2")]
    [InlineData(@"2\times 3\div 4+7\bmod 3+7\mod 3+2\ast 3-\frac{1}{2}++3+5!+5!!", "1.5+1+1+6-0.5+3+120+15")]
    [InlineData(@"x\cdot y+1.25\times 10^{-3}+.5", "xy+0.00125+0.5")]
    [InlineData(@"\sin 30", "1/2", false)]
    [InlineData(@"\operatorname{Ans}", "0")]
    public void TexMeansTheSameAsNaturplay(string tex, string linear, bool radians = true) => Assert.Equal(Linear(linear, radians), Tex(tex, radians));

    [Fact]
    public void TextIsACommentAndTexSpansPointIntoTheSource()
    {
        var result = Exact(@"\text{note} 2+\text { more}3", syntax: InputSyntax.Tex);
        Assert.Equal("5", result.Text);
        Assert.Equal(["note", " more"], result.Comments);
        var error = Assert.Throws<MathDomainException>(() => Exact(@"1+\frac{1}{0}", syntax: InputSyntax.Tex));
        Assert.Equal((MathErrorCode.DivisionByZero, 10, 3), (error.Code, error.SourceStart, error.SourceLength));
    }

    [Theory]
    [InlineData(@"\foo", MathErrorCode.UnsupportedNotation)]
    [InlineData(@"\operatorname{foo}(1)", MathErrorCode.UnsupportedNotation)]
    [InlineData(@"\mathrm{abc}", MathErrorCode.UnsupportedNotation)]
    [InlineData(@"\begin{cases}1\end{cases}", MathErrorCode.UnsupportedNotation)]
    [InlineData(@"\frac{1}", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\left( 1", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\left( 1 \right]", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\left/ 1 \right/", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\left( 1 \right", MathErrorCode.InvalidSyntax)]
    [InlineData(@"1<2", MathErrorCode.InvalidSyntax)]
    [InlineData(@"x_1", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\sin_1 x", MathErrorCode.InvalidSyntax)]
    [InlineData(@"1\", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\text abc", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\text", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\text{abc", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\begin{pmatrix}1&2\\3\end{pmatrix}", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\begin{pmatrix}1\end{bmatrix}", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\begin{pmatrix}1", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\begin{pmatrix}\end{pmatrix}", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\begin{pmatrix", MathErrorCode.InvalidSyntax)]
    [InlineData(@"{1+2", MathErrorCode.InvalidSyntax)]
    [InlineData(@"|1+2", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\lfloor 1", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\sqrt[3 8", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\mathrm{C}_{5}2", MathErrorCode.InvalidSyntax)]
    [InlineData(@"\frac^", MathErrorCode.InvalidSyntax)]
    [InlineData(@"", MathErrorCode.InvalidSyntax)]
    [InlineData(@"1+", MathErrorCode.InvalidSyntax)]
    [InlineData(@"(1", MathErrorCode.InvalidSyntax)]
    [InlineData(@"1}", MathErrorCode.InvalidSyntax)]
    public void UnsupportedOrMalformedTexIsRejectedAtItsSource(string input, MathErrorCode code)
    {
        var error = Assert.ThrowsAny<MathException>(() => Exact(input, syntax: InputSyntax.Tex));
        Assert.Equal(code, error.Code);
        Assert.InRange(error.SourceStart, 0, input.Length);
    }

    [Fact]
    public void TexInputIsBounded()
    {
        var limits = new ParseLimits(MaxLength: 10, MaxDepth: 2, MaxMatrixDimension: 2);
        var options = new EvaluationOptions { Syntax = InputSyntax.Tex, Mode = CalculationMode.Symbolic, Limits = limits };
        Assert.Throws<CalculationBudgetExceededException>(() => MathEngine.Evaluate(new string('1', 41), options));
        Assert.Throws<CalculationBudgetExceededException>(() => MathEngine.Evaluate(new string('{', 20) + "1" + new string('}', 20), options));
        Assert.Throws<CalculationBudgetExceededException>(() => MathEngine.Evaluate(@"\begin{pmatrix}1&2&3\end{pmatrix}", options));
        Assert.Throws<CalculationBudgetExceededException>(() => MathEngine.Evaluate(@"\begin{matrix}1\\2\\3\end{matrix}", options));
    }
}
