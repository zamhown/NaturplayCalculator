using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using NaturplayCalculator.Expressions;
using NaturplayMath.Calculation;
using NaturplayMath.Computation;
using AngleUnit = NaturplayMath.Text.AngleUnit;
using NumericFormat = NaturplayMath.Formatting.NumericFormat;

namespace NaturplayCalculator.Model
{
    public sealed class CalculationResult
    {
        public ExpressionNode Expression { get; internal set; }
        public ExpressionNode EvaluatedExpression => Value.Expression;
        public CalculationValue Value { get; internal set; }
        public MathValue Answer => Value.RequireNumeric();
        public IReadOnlyList<ExpressionNode> Steps { get; internal set; }
        public IReadOnlyList<string> Comments { get; internal set; }
    }

    /// <summary>
    /// Evaluates calculator input with the NaturplayMath engine. The input tree, comments and syntax errors come
    /// from the application parser that the editor shares; values, steps, conditions and other errors come from
    /// NaturplayMath, which parses the same Naturplay syntax.
    /// </summary>
    public sealed class CalculationEngine
    {
        // NaturplayMath checks its budget at finer granularity than the former evaluator.
        private const int OperationScale = 16;
        private static readonly NumericFormat Digits = new NumericFormat(15);

        public CalculationResult Evaluate(string input, CalculationOptions options = null, CancellationToken cancellationToken = default(CancellationToken))
        {
            options = options ?? new CalculationOptions();
            if (options.MaxOperations < 1 || options.MaxSteps < 0 || options.MaxSteps > 128 || options.Timeout <= TimeSpan.Zero || !Enum.IsDefined(typeof(CalculationMode), options.Mode))
                throw new ArgumentOutOfRangeException(nameof(options));
            cancellationToken.ThrowIfCancellationRequested();
            ExpressionLimits.Validate(input);
            var parsed = new ExpressionParser().Parse(input);
            using (var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                limit.CancelAfter(options.Timeout);
                var engineOptions = new EvaluationOptions
                {
                    Mode = options.Mode == CalculationMode.Symbolic ? NaturplayMath.Calculation.CalculationMode.Symbolic : NaturplayMath.Calculation.CalculationMode.Numeric,
                    AngleUnit = options.UseRadians ? AngleUnit.Radians : AngleUnit.Degrees,
                    PreviousAnswer = options.PreviousAnswer?.Exact ?? NaturplayBridge.Zero,
                    Variables = options.Variables?.ToDictionary(pair => pair.Key, pair => NaturplayBridge.ToExact(pair.Value), StringComparer.Ordinal),
                    MaxSteps = options.CaptureSteps ? options.MaxSteps : 0,
                    Format = Digits
                };
                try
                {
                    var context = new ComputationContext(limit.Token, (int)Math.Min(int.MaxValue, (long)options.MaxOperations * OperationScale));
                    var result = MathEngine.Evaluate(input, engineOptions, context);
                    var value = result.Approximation == null ? CalculationValue.FromExact(result.Value) : CalculationValue.FromDecimal(result.Value, result.Approximation);
                    var steps = new List<ExpressionNode>();
                    foreach (var step in result.Steps)
                    {
                        // A snapshot the editor parser cannot read is skipped rather than shown approximately.
                        try { steps.Add(new ExpressionParser().ParseStoredResult(step.Code).Root); }
                        catch (MathException) { }
                    }
                    return new CalculationResult { Expression = parsed.Root, Value = value, Steps = steps.AsReadOnly(), Comments = parsed.Comments };
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new MathException(CalculationResources.GetString("calculation_limit"));
                }
                catch (NaturplayMath.Exceptions.MathException error) { throw NaturplayBridge.Translate(error); }
            }
        }
    }

    public static class ExpressionLimits
    {
        public const int MaxLength = 4096;
        public const int MaxResultLength = 16384;
        public const int MaxDepth = 48;
        public const int MaxMatrixDimension = 32;

        public static void Validate(string input, int maxLength = MaxLength, int maxDepth = MaxDepth)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Length > maxLength) Fail();
            int depth = 0;
            bool comment = false, escaped = false;
            foreach (char c in input)
            {
                if (comment)
                {
                    if (c == ']' && !escaped) comment = false;
                    escaped = c == '\\' && !escaped;
                    continue;
                }
                if (c == '[') { comment = true; continue; }
                if (c == '(' && ++depth > maxDepth) Fail();
                if (c == ')') depth--;
            }
        }

        internal static void Fail() { throw new MathException(CalculationResources.GetString("calculation_limit")); }
    }
}
