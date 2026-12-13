using NaturplayMath.Calculation;
using NaturplayMath.Computation;
using NaturplayMath.Formatting;
using NaturplayMath.Numbers;
using NaturplayMath.Numerics;
using NaturplayMath.Serialization;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;

var third = NumberParser.ParseExact("1/3");
Console.WriteLine($"Exact fraction: {third}; times three: {third * new Rational(3)}");
var x = Expression.Symbol("x");
Console.WriteLine($"Preserved domain: {ExpressionFormatter.Format(x / x)}");
Console.WriteLine($"Exact identity: {ExpressionFormatter.Format(x.Sin().Pow(2) + x.Cos().Pow(2))}");

using var stop = new CancellationTokenSource();
var progress = new Progress<ComputationProgress>(p =>
{
    if (p.Stage is ComputationStage.Refining or ComputationStage.Completed)
        Console.WriteLine($"{p.OperationId}: {p.Stage}, {p.Elapsed}");
});
var result = await CalculationEngine.CalculateAsync("ln(sin(1))", new(new NumberFormat(100, trimTrailingZeros: false)),
    context: new(progress: progress), cancellationToken: stop.Token);
Console.WriteLine($"Certified decimal: {result.Text}");
Console.WriteLine($"Same exact expression, hexadecimal: {CalculationEngine.Calculate(result.Expression, new(new NumberFormat(32, 16))).Text}");
Console.WriteLine($"Principal complex square root: {(await CalculationEngine.CalculateComplexAsync("sqrt(-1)")).Text}");
Console.WriteLine($"Lossless JSON: {result.Expression == MathJson.DeserializeExpression(MathJson.Serialize(result.Expression))}");
// The calculator engine: Naturplay or TeX input, exact symbolic values and certified decimals.
var symbolic = new EvaluationOptions { Mode = CalculationMode.Symbolic };
Console.WriteLine($"Exact simplification: {MathEngine.Evaluate("(a+b)c+bc", symbolic).Text}");
var degrees = MathEngine.Evaluate("sin30[degrees]", symbolic with { AngleUnit = AngleUnit.Degrees });
Console.WriteLine($"Degree input: {degrees.Text}, comment: {degrees.Comments[0]}");
var cancelled = MathEngine.Evaluate("(x^2-1)/(x-1)", symbolic);
Console.WriteLine($"Cancellation keeps its condition: {cancelled.Text} where {cancelled.Conditions[0]}");
var tex = MathEngine.Evaluate(@"\begin{vmatrix}1&2\\3&4\end{vmatrix}+\frac{1}{2}", symbolic with { Syntax = InputSyntax.Tex });
Console.WriteLine($"TeX input: {tex.Text}; TeX output: {tex.Tex}");
var numeric = MathEngine.Evaluate("(1+1/1000000)^1000000", new() { Format = new(20) });
Console.WriteLine($"Certified significant digits: {numeric.Text}");
var answer = MathEngine.Evaluate("sqrt(8)", symbolic).Value;
Console.WriteLine($"Exact Ans in numeric mode: {MathEngine.Evaluate("Ans^2", new() { PreviousAnswer = answer }).Text}");
