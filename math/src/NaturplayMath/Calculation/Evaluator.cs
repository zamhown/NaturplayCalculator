using System.Numerics;
using NaturplayMath.Formatting;
using NaturplayMath.Numbers;
using NaturplayMath.Numerics;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;
namespace NaturplayMath.Calculation;

/// <summary>One traversal for both modes; errors carry the span of the offending operand.</summary>
internal sealed class Evaluator(EvaluationOptions options, ComputationSession session)
{
    private readonly ValueAlgebra algebra = new(session);
    private readonly Dictionary<SyntaxNode, MathValue> reduced = new(ReferenceEqualityComparer.Instance);
    private readonly List<MathStep> steps = [];
    private SyntaxNode root = null!;
    private bool Numeric => options.Mode == CalculationMode.Numeric;
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["sinrad"] = "sin", ["cosrad"] = "cos", ["tanrad"] = "tan", ["arcsin"] = "asin", ["arccos"] = "acos", ["arctan"] = "atan",
        ["arcsinrad"] = "asin", ["arccosrad"] = "acos", ["arctanrad"] = "atan", ["arsh"] = "asinh", ["arch"] = "acosh", ["arth"] = "atanh",
        ["Abs"] = "abs", ["Cov"] = "cov", ["nCr"] = "ncr", ["nPr"] = "npr"
    };

    internal MathResult Evaluate(MathDocument document)
    {
        root = document.Root;
        var value = Visit(root);
        value = value.WithConditions(ResolveConstant(algebra.Conditions));
        NumericValue? approximation = Numeric ? Approximator.Approximate(value, options.Format, session) : null;
        return new(document, value, approximation, steps.AsReadOnly());
    }
    private MathValue Visit(SyntaxNode node)
    {
        session.Check();
        MathValue value;
        try
        {
            value = node.Kind switch
            {
                SyntaxKind.Number => MathValue.From(Number(node.Text)),
                SyntaxKind.Symbol => Symbol(node.Text),
                SyntaxKind.Unary => algebra.Negate(Visit(node.Children[0])),
                SyntaxKind.Binary => algebra.Binary(Names.GetValueOrDefault(node.Text, node.Text), Visit(node.Children[0]), Visit(node.Children[1])),
                SyntaxKind.Call => Call(node.Text, Visit(node.Children[0])),
                _ => algebra.Matrix(node.Rows, node.Columns, node.Children.Select(Visit).ToArray())
            };
        }
        catch (MathException error)
        {
            var operand = node.Kind == SyntaxKind.Binary && node.Text == "/" ? node.Children[1] : node.Kind == SyntaxKind.Call ? node.Children[0] : node;
            throw error.AtSource(operand.Start, operand.Length);
        }
        if (steps.Count < options.MaxSteps && node.Kind != SyntaxKind.Number) Snapshot(node, value);
        return value;
    }
    private Scalar Number(string text)
    {
        int e = text.IndexOfAny(['e', 'E']);
        var mantissa = algebra.S.Constant(NumberParser.Parse(e < 0 ? text : text[..e], 10, session.BoundContext));
        if (e < 0) return mantissa;
        return algebra.S.Multiply(mantissa, algebra.S.Pow(Scalar.FromInteger(10), BigInteger.Parse(text[(e + 1)..], System.Globalization.CultureInfo.InvariantCulture)));
    }
    private MathValue Symbol(string name)
    {
        switch (name)
        {
            case "π": return MathValue.From(Scalar.Pi);
            case "e": return MathValue.From(Scalar.E);
            case "i": return MathValue.From(Scalar.I);
            case "?": throw new MathException(MathErrorCode.InvalidSyntax, "The expression is incomplete or invalid.");
            case "Ans": return Bound(options.PreviousAnswer ?? MathValue.From(Scalar.Zero));
        }
        if (options.Variables is not null && options.Variables.TryGetValue(name, out var value)) return Bound(value);
        if (Numeric) throw new UnboundSymbolException(name);
        return MathValue.From(Scalar.Symbol(name));
    }
    private MathValue Bound(MathValue value)
    {
        if (Numeric && !value.IsConstant) throw new UnboundSymbolException(value.Entries.SelectMany(e => e.FreeSymbols).First());
        foreach (var condition in value.Conditions) algebra.Require(condition);
        return value.WithoutConditions();
    }
    private MathValue Call(string name, MathValue argument)
    {
        bool degrees = options.AngleUnit == AngleUnit.Degrees;
        var toRadians = MathValue.From(algebra.S.Divide(Scalar.Pi, Scalar.FromInteger(180)));
        if (name is "sin" or "cos" or "tan" && degrees) argument = algebra.Binary("*", argument, toRadians);
        var result = algebra.Apply(Names.GetValueOrDefault(name, name), argument);
        return name is "arcsin" or "arccos" or "arctan" && degrees ? algebra.Binary("/", result, toRadians) : result;
    }
    /// <summary>Constant conditions undecided by exact rules are decided with certified enclosures where possible.</summary>
    private IEnumerable<Condition> ResolveConstant(IEnumerable<Condition> conditions)
    {
        foreach (var condition in conditions)
        {
            if (condition.Scalars.Any(s => !s.IsConstant) || Decide(condition) is not bool satisfied) { yield return condition; continue; }
            if (!satisfied) throw condition.Violation();
        }
    }
    private bool? Decide(Condition condition)
    {
        if (condition.Kind is not (ConditionKind.NonZero or ConditionKind.Range)) return null;
        try
        {
            var target = new Rational(1, BigInteger.One << 96);
            static bool Excludes(RealInterval x) => x.Lower.Sign > 0 || x.Upper.Sign < 0;
            var subject = ScalarEvaluator.EvaluateCore(condition.Subject, target, 8, session);
            if (condition.Kind == ConditionKind.NonZero) return Excludes(subject.Real) || subject.Imaginary is { } im && Excludes(im) ? true : null;
            // An order condition needs a real subject: a provably non-real one fails, an unresolved one stays.
            if (subject.Imaginary is { } imaginary) return Excludes(imaginary) ? false : null;
            bool? Compare(Scalar? bound, bool lower, bool inclusive)
            {
                if (bound is null) return true;
                var value = ScalarEvaluator.EvaluateCore(bound, target, 8, session);
                if (value.Imaginary is not null) return null;
                var (small, large) = lower ? (value.Real, subject.Real) : (subject.Real, value.Real);
                if (inclusive ? small.Upper <= large.Lower : small.Upper < large.Lower) return true;
                if (inclusive ? small.Lower > large.Upper : small.Lower >= large.Upper) return false;
                return null;
            }
            var low = Compare(condition.Lower, true, condition.LowerInclusive);
            var high = Compare(condition.Upper, false, condition.UpperInclusive);
            return low == false || high == false ? false : low == true && high == true ? true : null;
        }
        catch (InsufficientPrecisionException) { return null; }
    }
    private void Snapshot(SyntaxNode node, MathValue value)
    {
        reduced[node] = value;
        Display? Replace(SyntaxNode n)
        {
            if (!reduced.TryGetValue(n, out var v)) return null;
            if (!Numeric || !v.IsConstant) return DisplayBuilder.Value(v);
            try { return Approximator.Approximate(v, options.Format, session).Display; }
            catch (InsufficientPrecisionException) { return DisplayBuilder.Value(v); }
        }
        var display = DisplayBuilder.Syntax(root, Replace);
        var code = LinearWriter.Write(display, true);
        if (code == LinearWriter.Write(DisplayBuilder.Syntax(root, _ => null), true) || steps.Count > 0 && steps[^1].Code == code) return;
        steps.Add(new(LinearWriter.Write(display, false), code, TexWriter.Write(display)));
    }
}
