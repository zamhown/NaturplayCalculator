using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NaturplayCalculator.Expressions;
using Exact = NaturplayMath.Symbolics.MathValue;
using MathFormatter = NaturplayMath.Formatting.MathFormatter;
using NumericNumber = NaturplayMath.Formatting.NumericNumber;
using NumericValue = NaturplayMath.Formatting.NumericValue;

namespace NaturplayCalculator.Model
{
    public enum CalculationMode { Numeric, Symbolic }

    /// <summary>
    /// A calculation result. <see cref="Exact"/> is the value with its conditions; Ans, history and later
    /// conversions use it, never the displayed digits. A numeric result shows certified decimals.
    /// </summary>
    public sealed class CalculationValue
    {
        public CalculationMode Mode { get; }
        public Exact Exact { get; }
        /// <summary>The nearest double for legacy consumers; null for symbolic results and values outside the double range.</summary>
        public MathValue Numeric { get; }
        public ExpressionNode Expression { get; }
        public IReadOnlyList<string> Conditions { get; }
        public string Code => Expression.ToCode();
        public string DisplayText => Expression.ToDisplayString();
        public bool UsesFixedRadians => ExpressionFormatter.ContainsFixedRadians(Expression)
            || Conditions.Any(ExpressionFormatter.ConditionContainsFixedRadians);
        public IReadOnlyList<string> DisplayConditions => Array.AsReadOnly(Conditions.Select(ExpressionFormatter.DisplayCondition).ToArray());
        public Complex Cmx => RequireNumeric().Cmx;
        public Matrix Mtr => RequireNumeric().Mtr;
        public bool IsMatrix => Expression.Kind == ExpressionKind.Matrix;

        private CalculationValue(CalculationMode mode, Exact exact, ExpressionNode expression, MathValue numeric)
        {
            Mode = mode; Exact = exact; Expression = expression; Numeric = numeric;
            Conditions = Array.AsReadOnly(exact.Conditions.Select(MathFormatter.Code).Distinct(StringComparer.Ordinal).ToArray());
            if (Conditions.Count > 64 || Conditions.Sum(condition => condition.Length) > ExpressionLimits.MaxResultLength) ExpressionLimits.Fail();
        }
        private static ExpressionNode Display(string code) => new ExpressionParser().ParseStoredResult(code).Root;
        /// <summary>An exact result shown exactly.</summary>
        public static CalculationValue FromExact(Exact value)
            => new CalculationValue(CalculationMode.Symbolic, value ?? throw new ArgumentNullException(nameof(value)), Display(MathFormatter.Code(value.WithoutConditions())), null);
        /// <summary>An exact result shown by its certified decimals.</summary>
        public static CalculationValue FromDecimal(Exact value, NumericValue digits)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            if (digits == null) throw new ArgumentNullException(nameof(digits));
            return new CalculationValue(CalculationMode.Numeric, value, Display(digits.Code), Legacy(value, digits));
        }
        /// <summary>A stored legacy double result. Its exact value is the shortest round-trip decimal of each part.</summary>
        public static CalculationValue FromNumeric(MathValue value, IEnumerable<string> conditions = null)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            return new CalculationValue(CalculationMode.Numeric, NaturplayBridge.WithConditions(NaturplayBridge.ToExact(value), conditions), NumericExpression(value), value.Clone());
        }
        /// <summary>A stored legacy exact expression with its condition text.</summary>
        public static CalculationValue FromSymbolic(ExpressionNode expression, IEnumerable<string> conditions = null)
        {
            if (expression == null) throw new ArgumentNullException(nameof(expression));
            return FromExact(NaturplayBridge.WithConditions(NaturplayBridge.Evaluate(expression.ToCode()), conditions));
        }
        public CalculationValue Clone() => new CalculationValue(Mode, Exact, Expression, Numeric?.Clone());
        public MathValue RequireNumeric() => Numeric ?? throw new MathException(CalculationResources.GetString("symbolic_numeric_required"));
        public static implicit operator CalculationValue(MathValue value) => value == null ? null : FromNumeric(value);
        public override string ToString() => Numeric?.ToString() ?? DisplayText;

        // The nearest double to the exact value. 17 digits identify a double but not the double nearest a real
        // (√2 rounds to 1.4142135623730950, nearer the lower double); 30 certified digits leave no practical ambiguity.
        private static readonly NaturplayMath.Formatting.NumericFormat DoubleDigits = new NaturplayMath.Formatting.NumericFormat(30);
        /// <summary>The double view, or null when a part lies outside the double range (for example 171!).</summary>
        private static MathValue Legacy(Exact value, NumericValue display)
        {
            NumericValue digits;
            try { digits = NaturplayMath.Calculation.MathEngine.Approximate(value, DoubleDigits); }
            catch (NaturplayMath.Exceptions.MathException) { digits = display; }
            double Part(string text) => text == null ? 0 : double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
            var cells = digits.Cells.Select(cell => new Complex(Part(cell.Real), Part(cell.Imaginary))).ToArray();
            if (cells.Any(cell => !double.IsFinite(cell.Re) || !double.IsFinite(cell.Im))) return null;
            if (!digits.IsMatrix) return new MathValue(cells[0]);
            var matrix = new Matrix(digits.Rows, digits.Columns);
            for (int r = 0; r < digits.Rows; r++)
                for (int c = 0; c < digits.Columns; c++) matrix[r][c] = new Element(new MathValue(cells[r * digits.Columns + c]));
            return new MathValue(matrix);
        }

        internal static ExpressionNode NumericExpression(MathValue value)
        {
            if (value.IsMatrix)
            {
                var cells = new List<ExpressionNode>();
                for (int i = 0; i < value.Mtr.n; i++) for (int j = 0; j < value.Mtr.m; j++) cells.Add(NumericExpression(value.Mtr[i][j].Value));
                return ExpressionNode.Matrix(value.Mtr.n, value.Mtr.m, cells);
            }
            var number = value.Cmx;
            if (number.Im == 0) return ExpressionNode.Number(NumericText.Format(number.Re));
            var imaginary = Math.Abs(number.Im) == 1 ? ExpressionNode.Symbol("i") : ExpressionNode.Binary("*", ExpressionNode.Number(NumericText.Format(Math.Abs(number.Im))), ExpressionNode.Symbol("i"));
            if (number.Re == 0) return number.Im < 0 ? ExpressionNode.Unary("-", imaginary) : imaginary;
            return ExpressionNode.Binary(number.Im < 0 ? "-" : "+", ExpressionNode.Number(NumericText.Format(number.Re)), imaginary);
        }
    }
}
