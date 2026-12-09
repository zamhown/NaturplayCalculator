using System;
using System.Linq;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.History;
using NaturplayCalculator.Model;
using Xunit;

namespace NaturplayCalculator.Tests
{
    /// <summary>The calculation engine is NaturplayMath: exact values, certified digits and its error categories.</summary>
    [Collection(CalculationMessagesCollection.Name)]
    public class NaturplayEngineTests
    {
        private static CalculationValue Evaluate(string input, CalculationMode mode = CalculationMode.Numeric, bool radians = true, CalculationValue ans = null)
            => new CalculationEngine().Evaluate(input, new CalculationOptions { Mode = mode, UseRadians = radians, PreviousAnswer = ans ?? new MathValue(0) }).Value;

        [Theory]
        [InlineData("0.1+0.2", "0.3")]
        [InlineData("1/3", "0.333333333333333")]
        [InlineData("(1+1/1000000)^1000000", "2.71828046931938")]
        [InlineData("171!", "1.24101807021767E309")]
        [InlineData("(-1)^1.5", "-i")]
        [InlineData("(1,2,,3,4)^-1", "(-2,1,,1.5,-0.5)")]
        public void NumericResultsShowCertifiedDigits(string input, string expected) => Assert.Equal(expected, Evaluate(input).DisplayText);

        [Fact]
        public void DegreesAndLegacyDoubleViewAreExact()
        {
            Assert.Equal("0.5", Evaluate("sin(30)", radians: false).DisplayText);
            Assert.Equal(0.5, Evaluate("sin(30)", radians: false).Cmx.Re);
            Assert.Equal(Math.Sqrt(2), Evaluate("sqrt(2)").Cmx.Re);
            Assert.Equal(Math.PI + 1, Evaluate("pi+1").Cmx.Re);
        }

        [Fact]
        public void AnsKeepsTheExactValueInNumericMode()
        {
            var root = Evaluate("sqrt(2)");
            Assert.Equal("1.4142135623731", root.DisplayText);
            Assert.Equal("2", Evaluate("Ans^2", ans: root).DisplayText);
            Assert.Equal("1", Evaluate("Ans*3", ans: Evaluate("1/3")).DisplayText);
        }

        [Theory]
        [InlineData("floor(2.5)+ceil(2.5)", "5")]
        [InlineData("log(8,2)+exp(0)", "4")]
        [InlineData("det((1,2,,3,4))", "-2")]
        [InlineData("conj(3+4i)", "3-4i")]
        [InlineData("re(3+4i)+im(3+4i)", "7")]
        [InlineData("arg(-1)", "π")]
        public void SharedFunctionsParseRenderAndEvaluate(string input, string expected)
        {
            var value = Evaluate(input, CalculationMode.Symbolic);
            Assert.Equal(expected, value.DisplayText);
            Assert.False(string.IsNullOrEmpty(new ExpressionTexFormatter().Format(new ExpressionParser().Parse(input).Root, true, true).Latex));
        }

        [Theory]
        [InlineData("1/0", "division_by_zero", 2, 1)]
        [InlineData("(1,2,,2,4)^-1", "singular_matrix", 0, 13)]
        [InlineData("(1,2)+(1,2,,3,4)", "matrix_dimension_mismatch", 0, 16)]
        [InlineData("sin(1,2)", "matrix_not_supported", 3, 5)]
        [InlineData("2.5!", "integer_required", 0, 3)]
        public void EngineErrorsUseApplicationMessagesAndSpans(string input, string key, int start, int length)
        {
            var error = Assert.Throws<MathException>(() => Evaluate(input));
            Assert.Equal(CalculationResources.GetString(key), error.Message);
            Assert.Equal((start, length), (error.SourceStart, error.SourceLength));
        }

        [Fact]
        public void UnboundVariablesAndLimitsUseApplicationMessages()
        {
            Assert.Equal(string.Format(CalculationResources.GetString("unbound_variable"), "x"), Assert.Throws<MathException>(() => Evaluate("x+1")).Message);
            Assert.Equal(CalculationResources.GetString("calculation_limit"), Assert.Throws<MathException>(() => Evaluate("2^1000000000")).Message);
            var timeout = new CalculationOptions { Mode = CalculationMode.Symbolic, Timeout = TimeSpan.FromTicks(1) };
            Assert.Equal(CalculationResources.GetString("calculation_limit"), Assert.Throws<MathException>(() => new CalculationEngine().Evaluate("(a+b+c+d)^8", timeout)).Message);
        }

        [Fact]
        public void SessionsStoreExactValuesAndImportOlderVersions()
        {
            var exact = Evaluate("(x^2-1)/(x-1)", CalculationMode.Symbolic);
            var numeric = Evaluate("1/3");
            var restored = SessionCodec.Read(SessionCodec.Write(new CalculatorSession { Answer = exact, DraftAnswer = numeric }));
            Assert.Equal(exact.Exact, restored.Answer.Exact);
            Assert.Equal(new[] { "x-1 ≠ 0" }, restored.Answer.Conditions);
            Assert.Equal((CalculationMode.Numeric, "0.333333333333333"), (restored.DraftAnswer.Mode, restored.DraftAnswer.DisplayText));
            Assert.Equal("1", Evaluate("Ans*3", ans: restored.DraftAnswer).DisplayText);

            string legacy = "{\"version\":3,\"mode\":\"Symbolic\",\"draftMode\":\"Numeric\",\"draft\":\"\","
                + "\"answer\":{\"kind\":\"symbolic\",\"expression\":\"1\",\"conditions\":[\"a ≠ 0\"]},"
                + "\"draftPreviousAnswer\":{\"real\":0.1,\"imaginary\":0},\"draftUseRadians\":true,\"draftIsSolved\":false,\"draftAnswer\":null,\"history\":[]}";
            var imported = SessionCodec.Read(legacy);
            Assert.Equal(new[] { "a ≠ 0" }, imported.Answer.Conditions);
            Assert.Equal("1", imported.Answer.Code);
            Assert.Equal("3/10", Evaluate("Ans*3", CalculationMode.Symbolic, ans: imported.DraftPreviousAnswer).DisplayText);
        }
    }
}
