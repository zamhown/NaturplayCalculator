using System;
using System.Threading;
using NaturplayCalculator.Model;
using NaturplayMath.Computation;
using MathEngine = NaturplayMath.Calculation.MathEngine;
using NumericFormat = NaturplayMath.Formatting.NumericFormat;

namespace NaturplayCalculator.Presentation
{
    /// <summary>Creates a decimal view of a stored exact value, never its original input.</summary>
    public static class ResultFormatting
    {
        private static readonly NumericFormat Digits = new NumericFormat(15);

        public static bool TryCreateDecimal(CalculationValue value, bool useRadians, out CalculationValue result)
        {
            result = null;
            // A decimal result is already a view; its exact value stays in Exact.
            // Angles are fixed inside the exact value, so useRadians does not change it.
            if (value == null || value.Mode == CalculationMode.Numeric || !value.Exact.IsConstant) return false;
            try
            {
                using (var limit = new CancellationTokenSource(TimeSpan.FromMilliseconds(250)))
                {
                    var digits = MathEngine.Approximate(value.Exact, Digits, new ComputationContext(limit.Token));
                    var converted = CalculationValue.FromDecimal(value.Exact, digits);
                    if (converted.Code == value.Code) return false;
                    result = converted;
                    return true;
                }
            }
            // Uncertified digits, an oversized value or the time limit leave the exact result in place.
            catch (OperationCanceledException) { return false; }
            catch (NaturplayMath.Exceptions.MathException) { return false; }
            catch (Model.MathException) { return false; }
        }
    }
}
