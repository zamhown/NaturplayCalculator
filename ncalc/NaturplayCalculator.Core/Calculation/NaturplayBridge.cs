using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using NaturplayMath.Calculation;
using NaturplayMath.Exceptions;
using NaturplayMath.Symbolics;
using Exact = NaturplayMath.Symbolics.MathValue;
using EngineException = NaturplayMath.Exceptions.MathException;

namespace NaturplayCalculator.Model
{
    /// <summary>Conversions between the application's models and the NaturplayMath engine.</summary>
    internal static class NaturplayBridge
    {
        private static readonly EvaluationOptions Symbolic = new EvaluationOptions { Mode = NaturplayMath.Calculation.CalculationMode.Symbolic };
        internal static readonly Exact Zero = Exact.From(Scalar.Zero);

        /// <summary>Evaluates stored Naturplay code exactly, in radians, without Ans.</summary>
        internal static Exact Evaluate(string code)
        {
            try { return MathEngine.Evaluate(code, Symbolic).Value; }
            catch (EngineException error) { throw new FormatException("Invalid stored expression.", error); }
        }

        /// <summary>The exact binary value of the shortest round-trip decimal of a legacy double result.</summary>
        internal static Exact ToExact(MathValue legacy)
        {
            if (legacy == null || legacy.IsNull) return Zero;
            return Evaluate(Code(legacy));
        }
        private static string Code(MathValue value)
        {
            if (value.IsMatrix)
            {
                var rows = Enumerable.Range(0, value.Mtr.n).Select(r => string.Join(",", Enumerable.Range(0, value.Mtr.m).Select(c => Code(value.Mtr[r][c].Value))));
                return "(" + string.Join(",,", rows) + (value.Mtr.n * value.Mtr.m == 1 ? ",)" : ")");
            }
            double re = value.Cmx.Re, im = value.Cmx.Im;
            if (double.IsNaN(re) || double.IsNaN(im) || double.IsInfinity(re) || double.IsInfinity(im)) throw new FormatException("A stored number is not finite.");
            string Number(double x) => x.ToString("R", CultureInfo.InvariantCulture);
            if (im == 0) return "(" + Number(re) + ")";
            return "(" + Number(re) + (im < 0 ? "-" : "+") + Number(Math.Abs(im)) + "*i)";
        }

        internal static MathException Translate(EngineException error)
        {
            string message;
            switch (error.Code)
            {
                case MathErrorCode.DivisionByZero: message = CalculationResources.GetString("division_by_zero"); break;
                case MathErrorCode.IntegerRequired: message = CalculationResources.GetString("integer_required"); break;
                case MathErrorCode.CalculationLimit:
                case MathErrorCode.InsufficientPrecision: message = CalculationResources.GetString("calculation_limit"); break;
                case MathErrorCode.Undefined: message = CalculationResources.GetString("non_finite"); break;
                case MathErrorCode.UnboundVariable: message = string.Format(CultureInfo.CurrentCulture, CalculationResources.GetString("unbound_variable"), error.Argument); break;
                case MathErrorCode.MatrixNotSquare: message = CalculationResources.GetString("matrix_not_square"); break;
                case MathErrorCode.MatrixDimensionMismatch: message = CalculationResources.GetString("matrix_dimension_mismatch"); break;
                case MathErrorCode.MatrixProductMismatch: message = CalculationResources.GetString("matrix_product_mismatch"); break;
                case MathErrorCode.SingularMatrix: message = CalculationResources.GetString("singular_matrix"); break;
                case MathErrorCode.DivisionByMatrix: message = CalculationResources.GetString("division_by_matrix"); break;
                case MathErrorCode.MatrixDivision: message = CalculationResources.GetString("matrix_division"); break;
                case MathErrorCode.InvalidMatrixExponent: message = CalculationResources.GetString("invalid_matrix_exponent"); break;
                case MathErrorCode.MatrixNotSupported: message = CalculationResources.GetString("matrix_not_supported"); break;
                case MathErrorCode.InvalidStatisticsData: message = CalculationResources.GetString("invalid_statistics_data"); break;
                case MathErrorCode.RealRequired: message = CalculationResources.GetString("real_required"); break;
                default: message = CalculationResources.GetString("invalid_expression"); break;
            }
            return new MathException(message, error).AtSource(error.SourceStart, error.SourceLength);
        }

        // Stored condition text: "s ≠ 0", "s > b", "a ≤ s ≤ b", "s ∈ ℤ≥0", "s ∈ {−1, −3, …} ∪ ℤ≥0", "a, b ∈ ℤ".
        private static readonly Regex Comparison = new Regex(" (≤|<|≥|>) ", RegexOptions.CultureInvariant);
        private static readonly Regex Spacing = new Regex(@"\s*(!=|>=|<=|≠|≤|≥|<|>|∈)\s*", RegexOptions.CultureInvariant);
        internal static Condition ParseCondition(string condition)
        {
            if (condition == null) throw new FormatException("Invalid expression condition.");
            // Older sessions also wrote ASCII comparisons without spaces, such as "x!=0".
            string text = Spacing.Replace(condition.Trim(), match => " " + (match.Groups[1].Value == "!=" ? "≠" : match.Groups[1].Value == ">=" ? "≥" : match.Groups[1].Value == "<=" ? "≤" : match.Groups[1].Value) + " ");
            Scalar Term(string code)
            {
                var value = Evaluate(code);
                if (value.IsMatrix) throw new FormatException("A condition needs scalar terms.");
                return value.Scalar;
            }
            bool Strip(string suffix, out string head)
            {
                head = text.EndsWith(suffix, StringComparison.Ordinal) ? text.Substring(0, text.Length - suffix.Length) : null;
                return head != null;
            }
            if (Strip(" ≠ 0", out var nonzero)) return Condition.NonZero(Term(nonzero));
            if (Strip(" ∈ {−1, −3, …} ∪ ℤ≥0", out var odd)) return Condition.DoubleFactorialDomain(Term(odd));
            if (Strip(" ∈ ℤ≥0", out var natural)) return Condition.NonNegativeInteger(Term(natural));
            if (Strip(" ∈ ℤ", out var integers))
            {
                var pair = integers.Split(new[] { ", " }, StringSplitOptions.None);
                if (pair.Length != 2) throw new FormatException("Invalid expression condition.");
                return Condition.Integers(Term(pair[0]), Term(pair[1]));
            }
            var parts = Comparison.Split(text);
            if (parts.Length == 3)
            {
                bool inclusive = parts[1] == "≤" || parts[1] == "≥";
                return parts[1] == ">" || parts[1] == "≥"
                    ? Condition.Range(Term(parts[0]), Term(parts[2]), inclusive, null, false)
                    : Condition.Range(Term(parts[0]), null, false, Term(parts[2]), inclusive);
            }
            if (parts.Length == 5 && (parts[1] == "<" || parts[1] == "≤") && (parts[3] == "<" || parts[3] == "≤"))
                return Condition.Range(Term(parts[2]), Term(parts[0]), parts[1] == "≤", Term(parts[4]), parts[3] == "≤");
            throw new FormatException("Invalid expression condition.");
        }
        internal static Exact WithConditions(Exact value, IEnumerable<string> conditions)
            => conditions == null ? value : value.WithConditions(conditions.Select(ParseCondition).ToArray());
    }
}
