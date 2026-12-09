using System.Collections.Generic;
using System.Linq;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using Xunit;

namespace NaturplayCalculator.Tests;

/// <summary>Tests that read or replace the process-wide message table run alone.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CalculationMessagesCollection
{
    public const string Name = "Calculation messages";
}

[Collection(CalculationMessagesCollection.Name)]
public sealed class CalculatorMessagesTests
{
    [Fact]
    public void EveryEngineMessageHasAReadableDefaultAndAChineseTranslation()
    {
        // Hosts once showed raw keys such as "error_33" when they configured nothing.
        foreach (string key in CalculationResources.Keys)
        {
            Assert.NotEqual(key, CalculationResources.GetString(key));
            Assert.True(CalculatorMessages.Chinese.TryGetValue(key, out var chinese), key);
            Assert.Contains(chinese, c => c >= '\u4e00' && c <= '\u9fff');
        }
        Assert.Equal(CalculationResources.Keys.OrderBy(k => k, System.StringComparer.Ordinal),
            CalculatorMessages.Chinese.Keys.OrderBy(k => k, System.StringComparer.Ordinal));
        Assert.Contains("{0}", CalculatorMessages.Chinese["unbound_variable"]);
        Assert.Contains("{0}", CalculationResources.GetString("unbound_variable"));
    }

    [Theory]
    [InlineData("1/0", "division_by_zero")]
    [InlineData("(1,2,,2,4)^-1", "singular_matrix")]
    [InlineData("(1,2)+(1,2,,3,4)", "matrix_dimension_mismatch")]
    [InlineData("(1,2)*(1,2)", "matrix_product_mismatch")]
    [InlineData("abs((1,2))", "matrix_not_square")]
    [InlineData("sin(1,2)", "matrix_not_supported")]
    [InlineData("1/(1,2,,3,4)", "division_by_matrix")]
    [InlineData("(1,2,,3,4)/(1,2,,3,4)", "matrix_division")]
    [InlineData("(1,2,,3,4)^0.5", "invalid_matrix_exponent")]
    [InlineData("2.5!", "integer_required")]
    [InlineData("2^1000000000", "calculation_limit")]
    public void ConfiguredHostsReportEngineErrorsInChinese(string input, string key)
    {
        try
        {
            CalculatorMessages.Configure();
            var error = Assert.Throws<MathException>(() => new CalculationEngine().Evaluate(input));
            Assert.Equal(CalculatorMessages.Chinese[key], error.Message);
        }
        finally { CalculationResources.Configure(new Dictionary<string, string>()); }
    }

    [Fact]
    public void UnboundVariablesNameTheVariableInChinese()
    {
        try
        {
            CalculatorMessages.Configure();
            var error = Assert.Throws<MathException>(() => new CalculationEngine().Evaluate("x+1"));
            Assert.Equal(string.Format(CalculatorMessages.Chinese["unbound_variable"], "x"), error.Message);
        }
        finally { CalculationResources.Configure(new Dictionary<string, string>()); }
    }
}
