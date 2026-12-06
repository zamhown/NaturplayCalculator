using NaturplayMath.Formatting;
using NaturplayMath.Numbers;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;
namespace NaturplayMath.Calculation;

/// <summary>Symbolic keeps unbound single letters as real variables; Numeric requires values and adds a certified decimal.</summary>
public enum CalculationMode { Symbolic, Numeric }

public sealed record EvaluationOptions
{
    public InputSyntax Syntax { get; init; } = InputSyntax.Naturplay;
    public CalculationMode Mode { get; init; } = CalculationMode.Numeric;
    /// <summary>Applies to sin, cos, tan and their inverses; the rad functions always use radians.</summary>
    public AngleUnit AngleUnit { get; init; } = AngleUnit.Radians;
    /// <summary>The value of Ans, including its conditions. Absent means 0.</summary>
    public MathValue? PreviousAnswer { get; init; }
    public IReadOnlyDictionary<string, MathValue>? Variables { get; init; }
    /// <summary>Maximum number of whole-expression snapshots recorded while evaluating.</summary>
    public int MaxSteps { get; init; }
    public NumericFormat Format { get; init; } = new();
    public ParseLimits Limits { get; init; } = new();
}

/// <summary>A whole-expression snapshot after one reduction.</summary>
public sealed record MathStep(string Text, string Code, string Tex);

public sealed class MathResult
{
    public MathDocument Document { get; }
    /// <summary>The exact value with its conditions; Ans and history keep this value.</summary>
    public MathValue Value { get; }
    /// <summary>The certified decimal in numeric mode.</summary>
    public NumericValue? Approximation { get; }
    public IReadOnlyList<MathStep> Steps { get; }
    public IReadOnlyList<string> Comments => Document.Comments;
    public IReadOnlyList<string> Conditions => Array.AsReadOnly(Value.Conditions.Select(MathFormatter.Text).ToArray());
    public string Text => Approximation?.Text ?? MathFormatter.Text(Value);
    public string Code => Approximation?.Code ?? MathFormatter.Code(Value);
    public string Tex => Approximation?.Tex ?? MathFormatter.Tex(Value);
    internal MathResult(MathDocument document, MathValue value, NumericValue? approximation, IReadOnlyList<MathStep> steps)
    { Document = document; Value = value; Approximation = approximation; Steps = steps; }
}

/// <summary>The calculator engine: parse Naturplay or TeX input, evaluate exactly, and certify decimals on request.</summary>
public static class MathEngine
{
    public static MathDocument Parse(string input, InputSyntax syntax = InputSyntax.Naturplay, ParseLimits? limits = null, ComputationContext? context = null)
    {
        if (!Enum.IsDefined(syntax)) throw new ArgumentOutOfRangeException(nameof(syntax));
        var session = (context ?? ComputationContext.Default).Start();
        return syntax == InputSyntax.Tex ? TexParser.Parse(input, limits ?? new(), session) : NaturplayParser.Parse(input, limits ?? new(), session);
    }
    public static MathResult Evaluate(string input, EvaluationOptions? options = null, ComputationContext? context = null)
    {
        options ??= new();
        context ??= ComputationContext.Default;
        var session = context.Start();
        var document = Parse(input, options.Syntax, options.Limits, context.Bind(session));
        return Evaluate(document, options, context.Bind(session));
    }
    public static MathResult Evaluate(MathDocument document, EvaluationOptions? options = null, ComputationContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new();
        if (!Enum.IsDefined(options.Mode) || !Enum.IsDefined(options.AngleUnit)) throw new ArgumentOutOfRangeException(nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxSteps);
        var session = (context ?? ComputationContext.Default).Start();
        try
        {
            var result = new Evaluator(options, session).Evaluate(document);
            session.Report(ComputationStage.Completed, "calculation", force: true);
            return result;
        }
        catch (OperationCanceledException) { session.Report(ComputationStage.Cancelled, force: true); throw; }
        catch { session.Report(ComputationStage.Failed, force: true); throw; }
    }
    public static Task<MathResult> EvaluateAsync(string input, EvaluationOptions? options = null, ComputationContext? context = null, CancellationToken cancellationToken = default)
    {
        var snapshot = options?.Variables is null ? options : options with { Variables = options.Variables.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal) };
        return CalculationEngine.RunAsync(c => Evaluate(input, snapshot, c), context, cancellationToken);
    }
    /// <summary>Certified decimals of an exact value; a free variable in the value (not in its conditions) is an error.</summary>
    public static NumericValue Approximate(MathValue value, NumericFormat? format = null, ComputationContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!value.IsConstant) throw new UnboundSymbolException(value.Entries.SelectMany(e => e.FreeSymbols).First());
        return Approximator.Approximate(value, format ?? new(), (context ?? ComputationContext.Default).Start());
    }
}
