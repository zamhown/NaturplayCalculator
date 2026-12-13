using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NaturplayMath.Calculation;
using NaturplayMath.Formatting;
using NaturplayMath.Numbers;
using NaturplayMath.Symbolics;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Engine;

public class ApiContractTests
{
    private static readonly Scalar X = Scalar.Symbol("x");

    [Fact]
    public void ConstantConditionsAreDecidedWithCertifiedEnclosures()
    {
        MathResult With(params Condition[] conditions) => Exact("Ans+1", ans: MathValue.From(Scalar.One, conditions));
        Assert.Empty(With(Condition.NonZero(Scalar.Pi), Condition.Range(Scalar.Pi, Scalar.FromInteger(3), true, Scalar.FromInteger(4), false),
            Condition.NonZero(Scalar.I.Equals(Scalar.I) ? Exact("i+pi").Value.Scalar : Scalar.One), Condition.Range(Scalar.Pi, null, false, Scalar.FromInteger(4), true)).Conditions);
        Assert.Throws<MathDomainException>(() => With(Condition.Range(Scalar.Pi, Scalar.FromInteger(4), true, null, false)));
        Assert.Throws<MathDomainException>(() => With(Condition.Range(Scalar.Pi, null, false, Scalar.FromInteger(3), false)));
        Assert.Throws<MathDomainException>(() => With(Condition.Range(Exact("i+pi").Value.Scalar, Scalar.Zero, false, null, false)));
        var unresolved = Exact("ln(2)+ln(3)-ln(6)").Value.Scalar;
        Assert.Equal(3, With(Condition.NonZero(unresolved), Condition.Range(unresolved, Scalar.Zero, true, null, false), Condition.Integers(Scalar.Pi, Scalar.One)).Conditions.Count);
        Assert.Empty(With(Condition.Range(Scalar.Pi, unresolved, true, Scalar.FromInteger(4), true)).Conditions);
    }

    [Fact]
    public void ConditionsAreValuesWithExactDecisions()
    {
        Assert.Throws<ArgumentException>(() => Condition.Range(X, null, true, null, true));
        var one = Scalar.One; var two = Scalar.FromInteger(2);
        Assert.Equal(true, Condition.Range(one, Scalar.Zero, false, two, false).Decide());
        Assert.Equal(false, Condition.Range(two, Scalar.Zero, false, two, false).Decide());
        Assert.Equal(true, Condition.Range(two, Scalar.Zero, false, two, true).Decide());
        Assert.Equal(false, Condition.Range(Scalar.I, Scalar.Zero, false, null, false).Decide());
        Assert.Equal(true, Condition.NonNegativeInteger(two).Decide());
        Assert.Equal(false, Condition.NonNegativeInteger(Scalar.FromRational(new Rational(1, 2))).Decide());
        Assert.Equal(true, Condition.DoubleFactorialDomain(Scalar.FromInteger(-3)).Decide());
        Assert.Equal(false, Condition.DoubleFactorialDomain(Scalar.FromInteger(-2)).Decide());
        Assert.Equal(true, Condition.Integers(one, two).Decide());
        Assert.Null(Condition.NonZero(X).Decide());
        Assert.Equal(MathErrorCode.IntegerRequired, Condition.Integers(one, X).Violation().Code);
        Assert.True(Condition.NonZero(X).Equals((object)Condition.NonZero(X)));
        Assert.Equal(Condition.NonZero(X).GetHashCode(), Condition.NonZero(X).GetHashCode());
        Assert.False(Condition.NonZero(X).Equals(null));
        Assert.Equal(["x ≠ 0", "x > 0", "x ≥ 1", "x < 1", "x ≤ 1", "-1 < x < 1", "x ∈ ℤ≥0", "x ∈ {−1, −3, …} ∪ ℤ≥0", "x, 1 ∈ ℤ"], new[]
        {
            Condition.NonZero(X), Condition.Range(X, Scalar.Zero, false, null, false), Condition.Range(X, one, true, null, false), Condition.Range(X, null, false, one, false),
            Condition.Range(X, null, false, one, true), Condition.Range(X, Scalar.FromInteger(-1), false, one, false), Condition.NonNegativeInteger(X),
            Condition.DoubleFactorialDomain(X), Condition.Integers(X, one)
        }.Select(MathFormatter.Text));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.Text((Condition)null!));
    }

    [Fact]
    public void ValuesAndScalarsExposeImmutableStructure()
    {
        Assert.Throws<ArgumentException>(() => Scalar.Symbol(""));
        Assert.Throws<ArgumentException>(() => Scalar.Symbol("1x"));
        Assert.Throws<ArgumentException>(() => Scalar.Symbol("x-y"));
        Assert.Equal("_a1", Scalar.Symbol("_a1").FreeSymbols.Single());
        Assert.True(X.Equals((object)Scalar.Symbol("x")));
        Assert.False(X.Equals(null));
        Assert.Equal(X.GetHashCode(), Scalar.Symbol("x").GetHashCode());
        Assert.Equal(X.Key, X.ToString());
        Assert.False(Exact("1/x").Value.Scalar.TryGetRational(out _));
        Assert.False(Exact("1/x").Value.Scalar.TryGetGaussian(out _, out _));
        Assert.Equal(["x", "y"], Exact("ln(x)+sqrt(y)").Value.Scalar.FreeSymbols);
        Assert.False(Exact("sin(x)").Value.Scalar.IsConstant);
        Assert.True(Exact("sin(1)").Value.Scalar.IsRealValued);
        Assert.False(Exact("ln(2)").Value.Scalar.IsRealValued);
        Assert.True(Exact("ln(x)").Value.Scalar.IsRealValued);
        Assert.True(Exact("x yroot 3").Value.Scalar.IsRealValued);
        Assert.False(Exact("x yroot 2").Value.Scalar.IsRealValued);
        Assert.True(Exact("e^x+2^x").Value.Scalar.IsRealValued);
        Assert.False(Exact("x^(1/3)").Value.Scalar.IsRealValued);
        Assert.False(Exact("conj(sqrt(x))").Value.Scalar.IsRealValued);
        Assert.True(Exact("floor(x)+x!+Abs(x)").Value.Scalar.IsRealValued);
        Assert.Throws<ArgumentNullException>(() => MathValue.From(null!));
        Assert.Throws<ArgumentNullException>(() => MathValue.FromMatrix(null!));
        Assert.Throws<ArgumentException>(() => MathValue.FromMatrix(new Scalar[0, 1]));
        Assert.Throws<ArgumentNullException>(() => MathValue.FromMatrix(new Scalar[1, 1]));
        var matrix = Exact("(1,x,,y,2)").Value;
        Assert.Equal((2, 2, "y"), (matrix.Rows, matrix.Columns, matrix.FreeSymbols[1]));
        Assert.Throws<MathDomainException>(() => matrix.Scalar);
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[0, 2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => MathValue.From(X)[0, 1]);
        Assert.Equal(X, MathValue.From(X)[0, 0]);
        Assert.Equal(matrix.Key, matrix.ToString());
        Assert.True(matrix.Equals((object)Exact("(1,x,,y,2)").Value));
        Assert.Equal(matrix.GetHashCode(), Exact("(1,x,,y,2)").Value.GetHashCode());
        Assert.False(matrix.Equals(null));
        var conditioned = MathValue.From(X).WithConditions([Condition.NonZero(X), Condition.NonZero(X)]);
        Assert.Single(conditioned.Conditions);
        Assert.Equal(["x"], MathValue.From(Scalar.One, [Condition.NonZero(X)]).FreeSymbols);
    }

    [Fact]
    public async Task EngineEntryPointsValidateAndSnapshotTheirInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MathEngine.Parse("1", (InputSyntax)9));
        Assert.Throws<ArgumentNullException>(() => MathEngine.Evaluate((MathDocument)null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathEngine.Evaluate("1", new() { Mode = (CalculationMode)9 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathEngine.Evaluate("1", new() { AngleUnit = (AngleUnit)9 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => MathEngine.Evaluate("1", new() { MaxSteps = -1 }));
        var document = MathEngine.Parse("x+1");
        Assert.Equal((InputSyntax.Naturplay, "x+1", SyntaxKind.Binary), (document.Syntax, document.Source, document.Root.Kind));
        Assert.Equal("x+1", MathEngine.Evaluate(document, new() { Mode = CalculationMode.Symbolic }).Text);
        var variables = new Dictionary<string, MathValue> { ["x"] = MathValue.From(Scalar.FromInteger(2)) };
        var pending = MathEngine.EvaluateAsync("x^10", new() { Variables = variables });
        variables["x"] = MathValue.From(Scalar.FromInteger(3));
        Assert.Equal("1024", (await pending).Text);
        Assert.Equal("2", (await MathEngine.EvaluateAsync("1+1")).Text);
        Assert.Equal("0.333", MathEngine.Approximate(Exact("1/3").Value, new(3)).Text);
        Assert.Equal("(0.5,,1)", MathEngine.Approximate(Exact("(1/2,,1)").Value).Text);
        Assert.Throws<UnboundSymbolException>(() => MathEngine.Approximate(Exact("x").Value));
        Assert.Throws<ArgumentNullException>(() => MathEngine.Approximate(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericFormat(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericFormat(maxRefinements: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericFormat(rounding: (RoundingMode)9));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericFormat(minPlainExponent: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumericFormat(maxPlainExponent: -1));
        var numeric = Numeric("1/4");
        Assert.Equal(("0.25", "0.25", "0.25", "0.25"), (numeric.Text, numeric.Code, numeric.Tex, numeric.Approximation!.ToString()));
        Assert.Equal(("1/4", "1/4", @"\frac{1}{4}"), (Exact("1/4").Text, Exact("1/4").Code, Exact("1/4").Tex));
        Assert.True(MathFormatter.UsesAngleFunctions(Exact("sin(x)").Value));
        Assert.True(MathFormatter.UsesAngleFunctions(Exact("ln(arctan(x))").Value));
        Assert.True(MathFormatter.UsesAngleFunctions(Exact("Ans", ans: MathValue.From(Scalar.One, [Condition.NonZero(Exact("cos(x)").Value.Scalar)])).Value));
        Assert.False(MathFormatter.UsesAngleFunctions(Exact("ln(x)").Value));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.UsesAngleFunctions(null!));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.Text((MathValue)null!));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.Code((Scalar)null!));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.Text((Scalar)null!));
        Assert.Equal("2x", MathFormatter.Text(Exact("2x").Value.Scalar));
        Assert.Equal("2*x", MathFormatter.Code(Exact("2x").Value.Scalar));
    }

    [Fact]
    public void StepsAreWholeExpressionSnapshots()
    {
        var exact = MathEngine.Evaluate("(1+2)*3+sqrt(4)", new() { Mode = CalculationMode.Symbolic, MaxSteps = 16 });
        Assert.Equal(["3*3+√4", "9+√4", "9+2", "11"], exact.Steps.Select(s => s.Text));
        Assert.Equal("3*3+sqrt(4)", exact.Steps[0].Code);
        Assert.Equal(@"3\times 3+\sqrt{4}", exact.Steps[0].Tex);
        var numeric = MathEngine.Evaluate("1/3+D(1,2)", new() { MaxSteps = 2 });
        Assert.Equal(["0.333333333333333+D(1,2)", "0.333333333333333+0.25"], numeric.Steps.Select(s => s.Text));
        var structural = MathEngine.Evaluate("-(x mod 2)^T+E(x,,y)+Cov(x,y,,1,2)+(x)!!+2 nCr x-x yroot 3+x^-1", new() { Mode = CalculationMode.Symbolic, MaxSteps = 1 });
        Assert.Single(structural.Steps);
        Assert.Contains(@"\bmod", structural.Steps[0].Tex);
        var symbolicStep = MathEngine.Evaluate("ln(x)*pi", new() { MaxSteps = 3, Variables = new Dictionary<string, MathValue> { ["x"] = MathValue.From(Scalar.FromInteger(2)) } });
        Assert.Equal("0.693147180559945*π", symbolicStep.Steps[1].Text);
        // An intermediate that cannot be certified is shown exactly; no digits are invented for it.
        var undecided = MathEngine.Evaluate("0*sqrt(ln(2)+ln(3)-ln(6))", new() { MaxSteps = 8, Format = new(5, maxRefinements: 2) });
        Assert.Equal("0", undecided.Text);
        Assert.DoesNotContain(undecided.Steps, step => step.Text.Contains("0*0", StringComparison.Ordinal));
    }
}

public class ConditionCodeTests
{
    [Fact]
    public void ConditionCodeWritesEveryTermAsNaturplayCode()
    {
        static string First(string input) => MathFormatter.Code(Exact(input).Value.Conditions.First());
        Assert.Equal("cosrad(x) ≠ 0", First("tan(x)"));
        Assert.Equal("a*b-1 ≠ 0", First("1/(a*b-1)"));
        Assert.Equal("x > 0", First("ln(x)"));
        Assert.Equal("x ≥ 1", First("arch(x)"));
        Assert.Equal("-1 < x < 1", First("arth(x)"));
        Assert.Equal("-1 ≤ x ≤ 1", First("arccos(x)"));
        Assert.Equal("x ∈ ℤ≥0", First("x!"));
        Assert.Equal("x ∈ {−1, −3, …} ∪ ℤ≥0", First("x!!"));
        var choose = Exact("n nCr 2").Value.Conditions.Select(MathFormatter.Code).ToArray();
        Assert.Equal(["0 ≤ 2 ≤ n", "n, 2 ∈ ℤ"], choose.Order(StringComparer.Ordinal));
        Assert.Equal("x < 1", MathFormatter.Code(Condition.Range(Scalar.Symbol("x"), null, false, Scalar.One, false)));
        Assert.Equal("x ≤ 1", MathFormatter.Code(Condition.Range(Scalar.Symbol("x"), null, false, Scalar.One, true)));
        Assert.Throws<ArgumentNullException>(() => MathFormatter.Code((Condition)null!));
    }
}

public class AppIntegrationContractTests
{
    [Fact]
    public void NumericModeAcceptsValuesWhoseConditionsMentionVariables()
    {
        var unit = Exact("a/a").Value;
        Assert.True(unit.IsConstant);
        Assert.False(Exact("a").Value.IsConstant);
        Assert.False(Exact("(1,a)").Value.IsConstant);
        var next = Numeric("Ans+1", ans: unit);
        Assert.Equal(("2", "a ≠ 0"), (next.Text, next.Conditions.Single()));
        Assert.Equal("1", MathEngine.Approximate(unit).Text);
        var steps = MathEngine.Evaluate("Ans+1", new() { PreviousAnswer = unit, MaxSteps = 4 });
        Assert.Equal("1+1", steps.Steps[0].Text);
    }

    [Theory]
    [InlineData("Ans")]
    [InlineData("Ans+1")]
    public void StoredValuesCannotReferenceAns(string code)
    {
        var json = System.Text.Json.Nodes.JsonNode.Parse(NaturplayMath.Serialization.MathJson.Serialize(Exact("a").Value))!;
        json["code"] = code;
        Assert.Throws<FormatException>(() => NaturplayMath.Serialization.MathJson.DeserializeValue(json.ToJsonString()));
    }
}
