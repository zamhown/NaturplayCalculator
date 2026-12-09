using System;
using System.Collections.Generic;

namespace NaturplayCalculator.Model
{
    // The host supplies a snapshot of localized messages before starting workers.
    // Core calculations never access a view, ResourceLoader, or application state.
    public static class CalculationResources
    {
        private static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
        {
            ["calculation_limit"] = "This expression exceeds the calculation limit. Simplify it and try again.",
            ["integer_required"] = "This operation requires integers in its supported range.",
            ["non_finite"] = "The result is undefined or outside the supported numeric range.",
            ["division_by_zero"] = "Division by zero is undefined.",
            ["invalid_expression"] = "The expression is incomplete or invalid.",
            ["unbound_variable"] = "Variable {0} has no numeric value. Use symbolic mode to simplify expressions with variables.",
            ["matrix_not_square"] = "This operation requires a square matrix.",
            ["matrix_dimension_mismatch"] = "Both matrices must have the same numbers of rows and columns.",
            ["matrix_product_mismatch"] = "The left matrix needs as many columns as the right matrix has rows.",
            ["singular_matrix"] = "This matrix is not invertible.",
            ["division_by_matrix"] = "Division by a matrix is not supported.",
            ["matrix_division"] = "Dividing one matrix by another is not supported.",
            ["invalid_matrix_exponent"] = "A matrix power needs a known integer exponent.",
            ["matrix_not_supported"] = "This operation does not accept a matrix.",
            ["invalid_statistics_data"] = "The statistical data is invalid.",
            ["real_required"] = "This operation requires real numbers."
        };
        private static IReadOnlyDictionary<string, string> messages = new Dictionary<string, string>();

        /// <summary>Every message key the calculation engine reports.</summary>
        public static IEnumerable<string> Keys => Defaults.Keys;

        public static void Configure(IDictionary<string, string> values)
        {
            messages = new Dictionary<string, string>(values ?? throw new ArgumentNullException(nameof(values)));
        }

        public static string GetString(string key)
        {
            string value;
            if (messages.TryGetValue(key, out value) && !string.IsNullOrEmpty(value)) return value;
            return Defaults.TryGetValue(key, out value) ? value : key;
        }
    }
}
