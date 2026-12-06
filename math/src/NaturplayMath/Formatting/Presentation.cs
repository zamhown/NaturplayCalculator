using System.Globalization;
using System.Numerics;
using System.Text;
using NaturplayMath.Numbers;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;
namespace NaturplayMath.Formatting;

internal abstract record Display;
internal sealed record DNumber(string Text) : Display;
internal sealed record DSymbol(string Name) : Display;
internal sealed record DNegate(Display Value) : Display;
internal sealed record DSum(IReadOnlyList<(bool Negative, Display Term)> Terms) : Display;
internal sealed record DProduct(IReadOnlyList<Display> Factors, bool Explicit = false) : Display;
internal sealed record DFraction(Display Numerator, Display Denominator) : Display;
internal sealed record DPower(Display Base, Display Exponent) : Display;
/// <summary>Calculator function names; trigonometric results use the angle-fixed rad names.</summary>
internal sealed record DFunction(string Name, Display Argument) : Display;
internal sealed record DBinary(string Operator, Display Left, Display Right) : Display;
internal sealed record DMatrix(int Rows, int Columns, IReadOnlyList<Display> Cells) : Display;

/// <summary>Builds presentation trees from exact values, parse trees and certified decimals.</summary>
internal static class DisplayBuilder
{
    private static readonly Dictionary<string, string> FunctionNames = new(StringComparer.Ordinal)
    {
        ["sin"] = "sinrad", ["cos"] = "cosrad", ["tan"] = "tanrad", ["asin"] = "arcsinrad", ["acos"] = "arccosrad", ["atan"] = "arctanrad",
        ["asinh"] = "arsh", ["acosh"] = "arch", ["atanh"] = "arth", ["abs"] = "Abs"
    };
    /// <summary>A nonnegative coefficient or number-atom base; signs belong to the enclosing sum.</summary>
    internal static Display Rational(Rational value) => value.Denominator.IsOne
        ? new DNumber(value.Numerator.ToString(CultureInfo.InvariantCulture))
        : new DFraction(new DNumber(value.Numerator.ToString(CultureInfo.InvariantCulture)), new DNumber(value.Denominator.ToString(CultureInfo.InvariantCulture)));
    internal static Display Value(MathValue value) => value.IsMatrix
        ? new DMatrix(value.Rows, value.Columns, value.Entries.Select(Scalar).ToArray()) : Scalar(value.Scalar);
    internal static Display Scalar(Scalar value)
    {
        if (!value.Denominator.TryGetConstant(out _)) return new DFraction(Sum(value.Numerator), Sum(value.Denominator));
        BigInteger lcm = 1;
        foreach (var term in value.Numerator.Terms) lcm = lcm / BigInteger.GreatestCommonDivisor(lcm, term.Coefficient.Denominator) * term.Coefficient.Denominator;
        if (lcm.IsOne) return Sum(value.Numerator);
        var numerator = Sum(value.Numerator.Scale(new Rational(lcm)));
        return numerator is DNegate negative ? new DNegate(new DFraction(negative.Value, new DNumber(lcm.ToString(CultureInfo.InvariantCulture))))
            : new DFraction(numerator, new DNumber(lcm.ToString(CultureInfo.InvariantCulture)));
    }
    private static int Rank(Atom atom) => atom.Kind switch
    {
        AtomKind.Number => 0, AtomKind.Imaginary => 1, AtomKind.Pi => 2, AtomKind.E => 3, AtomKind.Symbol => 4, AtomKind.Function => 5, _ => 6
    };
    private static Display Sum(Polynomial polynomial)
    {
        if (polynomial.IsZero) return new DNumber("0");
        long Variables(Monomial m) => m.Factors.Where(f => f.Atom.Kind is AtomKind.Symbol or AtomKind.Function).Sum(f => (long)f.Power);
        var terms = polynomial.Terms.OrderByDescending(t => Variables(t.Monomial)).ThenBy(t => t.Monomial.PowerOf(Symbolics.Atom.I))
            .ThenBy(t => t.Monomial, Comparer<Monomial>.Create(Monomial.Compare)).ToList();
        int positive = terms.FindIndex(t => t.Coefficient.Sign > 0);
        if (positive > 0) { var first = terms[positive]; terms.RemoveAt(positive); terms.Insert(0, first); }
        var items = terms.Select(t => (t.Coefficient.Sign < 0, Term(t.Coefficient.Abs(), t.Monomial))).ToArray();
        if (items.Length == 1) return items[0].Item1 ? new DNegate(items[0].Item2) : items[0].Item2;
        return new DSum(items);
    }
    private static Display Term(Rational coefficient, Monomial monomial)
    {
        var factors = new List<Display>();
        if (!coefficient.IsOne || monomial.Factors.Count == 0) factors.Add(Rational(coefficient));
        foreach (var (atom, power) in monomial.Factors.OrderBy(f => Rank(f.Atom)).ThenBy(f => f.Atom.Key, StringComparer.Ordinal))
        {
            var factor = Atom(atom);
            factors.Add(power == 1 ? factor : new DPower(factor, new DNumber(power.ToString(CultureInfo.InvariantCulture))));
        }
        return factors.Count == 1 ? factors[0] : new DProduct(factors);
    }
    private static Display Atom(Atom atom)
    {
        switch (atom.Kind)
        {
            case AtomKind.Number: return Rational(atom.Base);
            case AtomKind.Pi: return new DSymbol("π");
            case AtomKind.E: return new DSymbol("e");
            case AtomKind.Imaginary: return new DSymbol("i");
            case AtomKind.Symbol: return new DSymbol(atom.Name);
            case AtomKind.Radical: return new DFunction("sqrt", new DNumber(atom.Radicand.ToString(CultureInfo.InvariantCulture)));
        }
        Display Arg(int index) => Value(atom.Arguments[index]);
        return atom.Name switch
        {
            "root" => new DBinary("yroot", Arg(0), Arg(1)),
            "pow" => new DPower(Arg(0), Arg(1)),
            "log" => new DFunction("log", new DMatrix(1, 2, [Arg(0), Arg(1)])),
            "ncr" or "npr" => new DBinary(atom.Name == "ncr" ? "nCr" : "nPr", Arg(0), Arg(1)),
            "mod" => new DBinary("mod", Arg(0), Arg(1)),
            _ => new DFunction(FunctionNames.GetValueOrDefault(atom.Name, atom.Name), Arg(0))
        };
    }
    /// <summary>A step snapshot: evaluated subtrees are shown by their values.</summary>
    internal static Display Syntax(SyntaxNode node, Func<SyntaxNode, Display?> replacement)
    {
        if (replacement(node) is { } value) return value;
        Display Child(int i) => Syntax(node.Children[i], replacement);
        return node.Kind switch
        {
            SyntaxKind.Number => new DNumber(node.Text),
            SyntaxKind.Symbol => new DSymbol(node.Text),
            SyntaxKind.Unary => new DNegate(Child(0)),
            SyntaxKind.Matrix => new DMatrix(node.Rows, node.Columns, node.Children.Select(c => Syntax(c, replacement)).ToArray()),
            SyntaxKind.Call => new DFunction(node.Text, Child(0)),
            _ => node.Text switch
            {
                "+" => new DSum([(false, Child(0)), (false, Child(1))]),
                "-" => new DSum([(false, Child(0)), (true, Child(1))]),
                "*" => new DProduct([Child(0), Child(1)], !node.IsImplicit),
                "/" => new DFraction(Child(0), Child(1)),
                "^" => new DPower(Child(0), Child(1)),
                _ => new DBinary(node.Text, Child(0), Child(1))
            }
        };
    }
    internal static Display Decimal(string text) => text.StartsWith('-') ? new DNegate(new DNumber(text[1..])) : new DNumber(text);
    internal static Display Complex(NumericNumber number)
    {
        if (number.Imaginary is null) return Decimal(number.Real);
        bool negative = number.Imaginary.StartsWith('-');
        var magnitude = negative ? number.Imaginary[1..] : number.Imaginary;
        Display imaginary = magnitude == "1" ? new DSymbol("i") : new DProduct([new DNumber(magnitude), new DSymbol("i")]);
        if (number.Real == "0") return negative ? new DNegate(imaginary) : imaginary;
        return new DSum([(false, Decimal(number.Real)), (negative, imaginary)]);
    }
}

/// <summary>Linear output: Naturplay code that parses back to the same value, or readable display text.</summary>
internal sealed class LinearWriter(bool code)
{
    private readonly StringBuilder text = new();
    internal static string Write(Display node, bool code) { var writer = new LinearWriter(code); writer.Visit(node); return writer.text.ToString(); }
    internal static int Precedence(Display node, bool code) => node switch
    {
        DSum => 10,
        DNegate => 25,
        DProduct p => code || p.Explicit ? 20 : 25,
        DFraction => 20,
        DBinary b => b.Operator == "yroot" ? 30 : 20,
        DPower => 30,
        DNumber n when n.Text.Contains('E') => 29,
        _ => 100
    };
    private void Wrap(Display node, int minimum)
    {
        bool group = Precedence(node, code) < minimum;
        if (group) text.Append('(');
        Visit(node);
        if (group) text.Append(')');
    }
    private static string FunctionName(string name, bool code) => code || !name.EndsWith("rad", StringComparison.Ordinal) ? name : name[..^3];
    private void Visit(Display node)
    {
        switch (node)
        {
            case DNumber n: text.Append(n.Text); break;
            case DSymbol s: text.Append(s.Name); break;
            case DNegate n:
                text.Append('-');
                if (n.Value is DNegate) { text.Append('('); Visit(n.Value); text.Append(')'); } else Wrap(n.Value, 11);
                break;
            case DSum sum:
                for (int i = 0; i < sum.Terms.Count; i++)
                {
                    var (negative, term) = sum.Terms[i];
                    if (negative) text.Append('-'); else if (i > 0) text.Append('+');
                    Wrap(term, negative || i > 0 ? 11 : 10);
                }
                break;
            case DProduct product:
                for (int i = 0; i < product.Factors.Count; i++)
                {
                    var factor = product.Factors[i];
                    var rendered = Write(factor, code);
                    if (i > 0 && (code || product.Explicit || !CanJuxtapose(product.Factors[i - 1], factor, text.ToString(), rendered))) text.Append('*');
                    bool group = Precedence(factor, code) < (i == 0 ? 20 : 21) || i > 0 && factor is DNegate;
                    text.Append(group ? "(" + rendered + ")" : rendered);
                }
                break;
            case DFraction f:
                Wrap(f.Numerator, 20); text.Append('/'); Wrap(f.Denominator, code ? 21 : 22);
                break;
            case DPower p:
                Wrap(p.Base, 31); text.Append('^');
                if (p.Exponent is DNegate) { text.Append('('); Visit(p.Exponent); text.Append(')'); } else Wrap(p.Exponent, 30);
                break;
            case DBinary b:
                Wrap(b.Left, b.Operator == "yroot" ? 31 : 20);
                text.Append(' ').Append(b.Operator).Append(' ');
                Wrap(b.Right, b.Operator == "yroot" ? 31 : 21);
                break;
            case DMatrix m:
                text.Append('(');
                for (int i = 0; i < m.Cells.Count; i++)
                {
                    if (i > 0) text.Append(i % m.Columns == 0 ? ",," : ",");
                    Visit(m.Cells[i]);
                }
                text.Append(m.Cells.Count == 1 ? ",)" : ")");
                break;
            default: Function((DFunction)node); break;
        }
    }
    private void Function(DFunction f)
    {
        switch (f.Name)
        {
            case "fact" or "dfact":
                // (n!)! is not n!!, and x^T! reads as x^(T!): such arguments keep their parentheses.
                bool group = Precedence(f.Argument, code) < 41 || f.Argument is DFunction { Name: "fact" or "dfact" or "transpose" };
                if (group) text.Append('(');
                Visit(f.Argument);
                text.Append(group ? ")" : "").Append(f.Name == "fact" ? "!" : "!!");
                return;
            case "transpose":
                // A^T^T would read as A^(T^T), so a transposed argument keeps its parentheses.
                if (f.Argument is DFunction { Name: "transpose" }) { text.Append('('); Visit(f.Argument); text.Append(')'); } else Wrap(f.Argument, 31);
                text.Append("^T");
                return;
            case "sqrt" when !code && (f.Argument is DNumber n && !n.Text.Contains('E') || f.Argument is DSymbol):
                text.Append('√'); Visit(f.Argument); return;
        }
        text.Append(!code && f.Name == "sqrt" ? "√" : FunctionName(f.Name, code));
        if (f.Argument is DMatrix) Visit(f.Argument);
        else { text.Append('('); Visit(f.Argument); text.Append(')'); }
    }
    /// <summary>Juxtaposed letters must not read as a different name, such as p·i as pi or l·n as ln.</summary>
    private static readonly string[] Names = FunctionCatalog.Tokens.Concat(["pi", "Ans", "yroot", "nCr", "nPr", "mod"]).ToArray();
    private static bool CanJuxtapose(Display left, Display right, string written, string next)
    {
        if (right is DNumber or DNegate || right is DPower { Base: DNumber }) return false;
        if (right is DFunction { Name: not ("sqrt" or "Abs" or "fact" or "dfact" or "transpose") } && left is not DNumber) return false;
        // Reading the letters back must not find a name that crosses the boundary, such as p·i as pi or a·b·s as abs.
        int tail = 0;
        while (tail < written.Length && char.IsAsciiLetter(written[^(tail + 1)])) tail++;
        int head = 0;
        while (head < next.Length && char.IsAsciiLetter(next[head])) head++;
        var letters = written[^tail..] + next[..head];
        for (int start = 0; start < tail; start++)
            if (Names.Any(n => start + n.Length > tail && start + n.Length <= letters.Length && string.Compare(letters, start, n, 0, n.Length, StringComparison.OrdinalIgnoreCase) == 0)) return false;
        return true;
    }
}

/// <summary>Standard math TeX for the naturplay.math-tex/1 protocol; braces group without drawing fences.</summary>
internal sealed class TexWriter
{
    private static readonly HashSet<string> Standard = new(StringComparer.Ordinal) { "sin", "cos", "tan", "arcsin", "arccos", "arctan", "sinh", "cosh", "tanh", "ln", "lg", "exp", "det", "arg" };
    private readonly StringBuilder text = new();
    internal static string Write(Display node) { var writer = new TexWriter(); writer.Visit(node); return writer.text.ToString(); }
    private void Group(Display node, bool visible)
    {
        if (visible) text.Append(@"\left(");
        Visit(node);
        if (visible) text.Append(@"\right)");
    }
    private static bool IsSum(Display node) => node is DSum;
    private void Visit(Display node)
    {
        switch (node)
        {
            case DNumber n:
                int e = n.Text.IndexOf('E');
                if (e < 0) text.Append(n.Text);
                else text.Append(n.Text[..e]).Append(@"\times 10^{").Append(n.Text[(e + 1)..]).Append('}');
                break;
            case DSymbol s: text.Append(s.Name switch { "π" => @"\pi ", "Ans" => @"\operatorname{Ans}", _ => s.Name }); break;
            case DNegate n: text.Append('-'); Group(n.Value, n.Value is DSum or DNegate || n.Value is DProduct { Explicit: true }); break;
            case DSum sum:
                for (int i = 0; i < sum.Terms.Count; i++)
                {
                    var (negative, term) = sum.Terms[i];
                    if (negative) text.Append('-'); else if (i > 0) text.Append('+');
                    Group(term, i > 0 && (IsSum(term) || term is DNegate) || negative && IsSum(term));
                }
                break;
            case DProduct product:
                for (int i = 0; i < product.Factors.Count; i++)
                {
                    var factor = product.Factors[i];
                    if (i > 0 && (product.Explicit || factor is DNumber or DNegate || factor is DPower { Base: DNumber })) text.Append(@"\times ");
                    Group(factor, IsSum(factor) || i > 0 && factor is DNegate || factor is DBinary { Operator: "mod" });
                }
                break;
            case DFraction f:
                text.Append(@"\frac{"); Visit(f.Numerator); text.Append("}{"); Visit(f.Denominator); text.Append('}');
                break;
            case DPower p:
                Group(p.Base, p.Base is DSum or DNegate or DProduct or DFraction or DPower || p.Base is DNumber { Text: var t } && t.Contains('E') || p.Base is DFunction { Name: "transpose" } || p.Base is DBinary { Operator: not "yroot" });
                text.Append("^{"); Visit(p.Exponent); text.Append('}');
                break;
            case DBinary b: Binary(b); break;
            case DMatrix m: Matrix(m, "pmatrix"); break;
            default: Function((DFunction)node); break;
        }
    }
    private void Binary(DBinary b)
    {
        switch (b.Operator)
        {
            case "yroot": text.Append(@"\sqrt["); Visit(b.Right); text.Append("]{"); Visit(b.Left); text.Append('}'); break;
            case "mod": Group(b.Left, IsSum(b.Left)); text.Append(@"\bmod "); Group(b.Right, IsSum(b.Right) || b.Right is DNegate or DProduct or DFraction); break;
            default:
                text.Append(b.Operator == "nCr" ? @"\mathrm{C}_{" : @"\mathrm{A}_{"); Visit(b.Left); text.Append("}^{"); Visit(b.Right); text.Append('}');
                break;
        }
    }
    private void Matrix(DMatrix m, string environment, bool statistics = false)
    {
        text.Append(@"\begin{").Append(environment).Append('}');
        for (int r = 0; r < m.Rows; r++)
        {
            if (r > 0) text.Append(@"\\");
            if (statistics) text.Append(r % 2 == 0 ? @"\mathrm{X:}&" : @"\mathrm{Y:}&");
            for (int c = 0; c < m.Columns; c++) { if (c > 0) text.Append('&'); Visit(m.Cells[r * m.Columns + c]); }
        }
        text.Append(@"\end{").Append(environment).Append('}');
    }
    private void Function(DFunction f)
    {
        string name = f.Name.EndsWith("rad", StringComparison.Ordinal) ? f.Name[..^3] : f.Name;
        switch (name)
        {
            case "sqrt": text.Append(@"\sqrt{"); Visit(f.Argument); text.Append('}'); return;
            case "Abs" when f.Argument is DMatrix m: Matrix(m, "vmatrix"); return;
            case "Abs": text.Append(@"\left|"); Visit(f.Argument); text.Append(@"\right|"); return;
            case "floor" or "ceil": text.Append(name == "floor" ? @"\left\lfloor " : @"\left\lceil "); Visit(f.Argument); text.Append(name == "floor" ? @"\right\rfloor " : @"\right\rceil "); return;
            case "conj": text.Append(@"\overline{"); Visit(f.Argument); text.Append('}'); return;
            case "transpose": Group(f.Argument, f.Argument is DSum or DNegate or DProduct or DFraction or DPower or DBinary or DFunction { Name: "transpose" }); text.Append(@"^{\mathrm{T}}"); return;
            case "fact" or "dfact":
                Group(f.Argument, f.Argument is DSum or DNegate or DProduct or DFraction or DPower or DBinary || f.Argument is DNumber { Text: var t } && t.Contains('E') || f.Argument is DFunction { Name: "transpose" or "fact" or "dfact" });
                text.Append(name == "fact" ? "!" : "!!"); return;
            case "log" when f.Argument is DMatrix { Columns: 2, Rows: 1 } m:
                text.Append(@"\log_{"); Visit(m.Cells[1]); text.Append(@"}\left("); Visit(m.Cells[0]); text.Append(@"\right)"); return;
        }
        text.Append(Standard.Contains(name) ? "\\" + name + " " : name == "rho" ? @"\rho " : name == "log" ? @"\log " : @"\operatorname{" + name switch
        { "E" => "Ex", "D" => "Dx", "Cov" => "cov", "re" => "Re", "im" => "Im", _ => name } + "}");
        if (f.Argument is DMatrix matrix) Matrix(matrix, "pmatrix", name is "Cov" or "rho");
        else { text.Append(@"\left("); Visit(f.Argument); text.Append(@"\right)"); }
    }
}

/// <summary>Presentation of exact values: display text, re-parsable Naturplay code and TeX. Conditions use display text.</summary>
public static class MathFormatter
{
    public static string Text(MathValue value) => LinearWriter.Write(DisplayBuilder.Value(Checked(value)), false);
    public static string Code(MathValue value) => LinearWriter.Write(DisplayBuilder.Value(Checked(value)), true);
    public static string Tex(MathValue value) => TexWriter.Write(DisplayBuilder.Value(Checked(value)));
    public static string Text(Scalar value) => LinearWriter.Write(DisplayBuilder.Scalar(value ?? throw new ArgumentNullException(nameof(value))), false);
    public static string Code(Scalar value) => LinearWriter.Write(DisplayBuilder.Scalar(value ?? throw new ArgumentNullException(nameof(value))), true);
    private static MathValue Checked(MathValue value) => value ?? throw new ArgumentNullException(nameof(value));
    public static string Text(Condition condition) => Condition(condition, Text);
    /// <summary>The same layout with every term as Naturplay code, e.g. <c>cosrad(x) ≠ 0</c>.</summary>
    public static string Code(Condition condition) => Condition(condition, Code);
    private static string Condition(Condition condition, Func<Scalar, string> S)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return condition.Kind switch
        {
            ConditionKind.NonZero => S(condition.Subject) + " ≠ 0",
            ConditionKind.Range when condition.Upper is null => S(condition.Subject) + (condition.LowerInclusive ? " ≥ " : " > ") + S(condition.Lower!),
            ConditionKind.Range when condition.Lower is null => S(condition.Subject) + (condition.UpperInclusive ? " ≤ " : " < ") + S(condition.Upper),
            ConditionKind.Range => S(condition.Lower) + (condition.LowerInclusive ? " ≤ " : " < ") + S(condition.Subject) + (condition.UpperInclusive ? " ≤ " : " < ") + S(condition.Upper!),
            ConditionKind.NonNegativeInteger => S(condition.Subject) + " ∈ ℤ≥0",
            ConditionKind.DoubleFactorialDomain => S(condition.Subject) + " ∈ {−1, −3, …} ∪ ℤ≥0",
            _ => S(condition.Subject) + ", " + S(condition.Second!) + " ∈ ℤ"
        };
    }
    /// <summary>True when trigonometric functions occur; their angles are fixed in radians inside the value.</summary>
    public static bool UsesAngleFunctions(MathValue value)
    {
        static bool Atom(Atom atom) => atom.Kind == AtomKind.Function && (atom.Name is "sin" or "cos" or "tan" or "asin" or "acos" or "atan"
            || atom.Arguments.Any(Uses));
        static bool Uses(MathValue v) => v.Entries.Any(s => s.Atoms.Any(Atom)) || v.Conditions.Any(c => c.Scalars.Any(s => s.Atoms.Any(Atom)));
        return Uses(value ?? throw new ArgumentNullException(nameof(value)));
    }
}
