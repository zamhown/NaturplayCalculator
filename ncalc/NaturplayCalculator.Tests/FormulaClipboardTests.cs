using System;
using System.Collections.Generic;
using NaturplayCalculator.Model;
using NaturplayCalculator.Expressions;
using Xunit;

namespace NaturplayCalculator.Tests;

// The clipboard carries the formula as standard TeX, exactly as the page shows it, and
// reading that TeX gives the stored formula back. The stored text itself never leaves the editor.
public sealed class FormulaClipboardTests
{
    private static string Tex(string source) => ExpressionPreview.Create(source, true).Formula.Latex;

    private static string Read(string tex)
    {
        Assert.True(TexSourceReader.TryRead(tex, out string source), "Unreadable: " + tex);
        return source;
    }

    private static int Count(string text, string token)
    {
        int count = 0;
        for (int at = text.IndexOf(token, StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal)) count++;
        return count;
    }

    [Theory]
    [InlineData("((1)/(2))", @"\frac{1}{2}")]
    [InlineData("2*((3)/(4))", @"2\times \frac{3}{4}")]
    [InlineData("9+(((((6)))))", @"9+\left(\left(\left(\left(\left(6\right)\right)\right)\right)\right)")]
    [InlineData("sin(30)", @"\sin \left(30\right)")]
    [InlineData("(50/100)", @"50\%")]
    [InlineData("2^(3)", @"2^{3}")]
    [InlineData("sqrt(2)", @"\sqrt{2}")]
    [InlineData("3.14159", "3.14159")]
    // Juxtaposed factors stay apart, so that 2 e 3 is never read as a number in scientific notation.
    [InlineData("2 e 3", "2 e 3")]
    [InlineData("2 π", @"2 \pi ")]
    [InlineData("(1+2) (3+4)", @"\left(1+2\right) \left(3+4\right)")]
    // An empty slot is a box; the operand still awaited at either end is not part of the text.
    [InlineData("((1)/())", @"\frac{1}{\square }")]
    [InlineData("2+", "2+")]
    [InlineData("^2", "^{2}")]
    public void TheClipboardTextIsTheFormulaAsThePageShowsIt(string source, string expected) =>
        Assert.Equal(expected, ExpressionPreview.ToTex(source));

    [Theory]
    [InlineData("{\"a\":1}")]
    [InlineData("<a/>")]
    public void TextThatIsNotAFormulaHasNoTex(string source) => Assert.Null(ExpressionPreview.ToTex(source));

    [Theory]
    [InlineData(@"\frac{1}{2}", "((1)/(2))")]
    [InlineData(@"{\frac{1}{2}}", "((1)/(2))")]
    [InlineData(@"2\times \frac{3}{4}", "2*((3)/(4))")]
    [InlineData(@"\frac{1}{\square }", "((1)/())")]
    [InlineData(@"\frac{1}{\phantom{0}}", "((1)/())")]
    [InlineData(@"9+\left(\left(6\right)\right)", "9+((6))")]
    [InlineData(@"9+\left(6\right.", "9+(6")]
    [InlineData(@"\sin \left(30\right)^{2}", "sin(30)^(2)")]
    [InlineData(@"\sin 30", "sin 30")]
    // What follows a function with its parentheses applies to the function, not to the parentheses.
    [InlineData(@"\sin \left(30\right)!", "sin(30)!")]
    [InlineData(@"\sin \left(30\right)\%", "(sin(30)/100)")]
    [InlineData(@"\sqrt{2}+\sqrt[3]{8}", "sqrt(2)+(8) yroot (3)")]
    [InlineData(@"50\%", "(50/100)")]
    [InlineData(@"\left(1+2\right)\%", "((1+2)/100)")]
    [InlineData(@"2 e 3", "2 e 3")]
    [InlineData(@"2e3", "2 e 3")]
    [InlineData(@"2\pi ", "2 π")]
    [InlineData(@"\left(1+2\right)\left(3+4\right)", "(1+2) (3+4)")]
    [InlineData(@"6\div 2", "6÷2")]
    [InlineData(@"10\bmod 3", "10 mod 3")]
    [InlineData(@"5!", "5!")]
    [InlineData(@"\left(2+3\right)!", "(2+3)!")]
    [InlineData(@"x^{\mathrm{T}}", "x^T")]
    [InlineData(@"\mathrm{C}_{5}^{2}", "(5) nCr (2)")]
    [InlineData(@"\mathrm{A}_{5}^{2}", "(5) nPr (2)")]
    [InlineData(@"\left|1-5\right|", "Abs(1-5)")]
    [InlineData(@"\operatorname{Ans}\times 3", "Ans*3")]
    [InlineData(@"\begin{pmatrix}1&2\\3&4\end{pmatrix}", "(1,2,,3,4)")]
    [InlineData(@"\operatorname{det}\begin{pmatrix}1&2\\3&4\end{pmatrix}", "det((1,2,,3,4))")]
    [InlineData(@"e^{2}", "e^(2)")]
    [InlineData(@"2\times -3", "2*-3")]
    // TeX written elsewhere.
    [InlineData(@"\dfrac{a}{b}", "((a)/(b))")]
    [InlineData(@"x^2", "x^(2)")]
    [InlineData(@"2\cdot 3", "2*3")]
    public void ReadingTexGivesTheStoredFormula(string tex, string expected) => Assert.Equal(expected, Read(tex));

    [Theory]
    [InlineData(@"\alpha +1")]
    [InlineData(@"0.333\ldots ")]
    [InlineData(@"\frac{1}")]
    [InlineData(@"\left(1+2")]
    public void TexThatCannotBeStoredIsRejected(string tex) => Assert.False(TexSourceReader.TryRead(tex, out _));

    // Copy, paste and copy again: the text does not change, and neither does the value.
    [Theory]
    [InlineData("1+2/(3)")]
    [InlineData("(1+2)/(3)")]
    [InlineData("2*(3/(4))")]
    [InlineData("6÷((2)/(3))")]
    [InlineData("(((1)/(2)))^2")]
    [InlineData("2^(3)^(2)")]
    [InlineData("sqrt(2)^2")]
    [InlineData("8 yroot (3)")]
    [InlineData("5 nCr 2")]
    [InlineData("(50/100)")]
    [InlineData("200*(5/100)")]
    [InlineData("-5/100")]
    [InlineData("2 π")]
    [InlineData("2 e 3")]
    [InlineData("6÷2 π")]
    [InlineData("sin(30)^2")]
    [InlineData("sin(π÷2) cos(0)")]
    [InlineData("Abs(1-5)*2")]
    [InlineData("3!+(2+3)!")]
    [InlineData("2*-3")]
    [InlineData("2--3")]
    [InlineData("9+(((((6)))))")]
    [InlineData("10 mod 3")]
    [InlineData("e^(2)")]
    [InlineData("2^(-1)")]
    [InlineData("det((1,2,,3,4))")]
    public void CopyingPastingAndCopyingAgainChangesNeitherTheTextNorTheValue(string source)
    {
        string tex = ExpressionPreview.ToTex(source);
        string pasted = Read(tex);
        Assert.Equal(tex, ExpressionPreview.ToTex(pasted));
        var engine = new CalculationEngine();
        Assert.Equal(engine.Evaluate(source).Value.Code, engine.Evaluate(pasted).Value.Code);
        // What the keypad would have written: every fraction with the pair of its own.
        Assert.Empty(ExpressionPreview.Create(pasted, true).Formula.BareFractions);
    }

    private sealed record Sample(string Source, int Drawn);

    private static Sample Expression(Random random, int depth)
    {
        var sample = Term(random, depth);
        for (int more = depth > 0 ? random.Next(3) : 0; more > 0; more--)
        {
            var next = Term(random, depth);
            sample = new Sample(sample.Source + (random.Next(2) == 0 ? "+" : "-") + next.Source, sample.Drawn + next.Drawn);
        }
        return sample;
    }

    private static Sample Term(Random random, int depth)
    {
        var sample = Factor(random, depth);
        for (int more = depth > 0 ? random.Next(2) : 0; more > 0; more--)
        {
            var next = Factor(random, depth);
            sample = new Sample(sample.Source + (random.Next(2) == 0 ? "*" : "÷") + next.Source, sample.Drawn + next.Drawn);
        }
        return sample;
    }

    private static Sample Factor(Random random, int depth)
    {
        var atom = Atom(random, depth);
        if (depth == 0) return atom;
        switch (random.Next(6))
        {
            case 0:
                var exponent = Expression(random, depth - 1);
                return new Sample(atom.Source + "^(" + exponent.Source + ")", atom.Drawn + exponent.Drawn);
            case 1:
                // A factorial stands after a number or a written group.
                var operand = random.Next(2) == 0 ? Number(random) : Group(random, depth);
                return new Sample(operand.Source + "!", operand.Drawn);
            default: return atom;
        }
    }

    private static Sample Number(Random random) =>
        new(random.Next(1, 1000) + (random.Next(4) == 0 ? "." + random.Next(1, 100) : ""), 0);

    // A parenthesis the user wrote: the only kind, besides a function's, that is drawn.
    private static Sample Group(Random random, int depth)
    {
        var inner = Expression(random, depth - 1);
        return new Sample("(" + inner.Source + ")", inner.Drawn + 1);
    }

    private static Sample Atom(Random random, int depth)
    {
        if (depth == 0) return random.Next(5) == 0 ? new Sample("π", 0) : Number(random);
        switch (random.Next(9))
        {
            case 0: return Group(random, depth);
            case 1:
                var numerator = Expression(random, depth - 1); var denominator = Expression(random, depth - 1);
                return new Sample("((" + numerator.Source + ")/(" + denominator.Source + "))", numerator.Drawn + denominator.Drawn);
            case 2:
                var argument = Expression(random, depth - 1);
                return new Sample((random.Next(2) == 0 ? "sin(" : "ln(") + argument.Source + ")", argument.Drawn + 1);
            case 3:
                var radicand = Expression(random, depth - 1);
                return new Sample("sqrt(" + radicand.Source + ")", radicand.Drawn);
            case 4:
                var percent = random.Next(2) == 0 ? Number(random) : Group(random, depth);
                return new Sample("(" + percent.Source + "/100)", percent.Drawn);
            default: return Atom(random, 0);
        }
    }

    [Theory]
    [InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)]
    public void EveryFormulaHasOneTextAndEveryTextOneFormula(int seed)
    {
        var random = new Random(seed);
        var seen = new Dictionary<string, string>();
        for (int i = 0; i < 400; i++)
        {
            var sample = Expression(random, 1 + i % 3);
            string source = sample.Source, shown = Tex(source), tex = ExpressionPreview.ToTex(source);
            // The page draws the parentheses that were written and the parentheses of functions.
            Assert.True(sample.Drawn == Count(shown, @"\left("), source + "\n" + shown);
            Assert.Equal(0, Count(shown, @"\right."));
            Assert.Empty(ExpressionPreview.Create(source, true).Formula.BareFractions);
            // Reading either text gives exactly the stored formula back.
            Assert.Equal(source, Read(tex));
            Assert.Equal(source, Read(shown));
            // So two different formulas never look the same.
            if (seen.TryGetValue(tex, out string other)) Assert.Equal(other, source);
            seen[tex] = source;
        }
    }
}
