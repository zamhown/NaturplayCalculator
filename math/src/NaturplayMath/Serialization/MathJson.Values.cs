using System.Text.Json;
using NaturplayMath.Calculation;
using NaturplayMath.Formatting;
using NaturplayMath.Symbolics;
using NaturplayMath.Text;
namespace NaturplayMath.Serialization;

public static partial class MathJson
{
    /// <summary>An exact value as re-parsable Naturplay code with structured conditions; display text is never stored.</summary>
    public static string Serialize(MathValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Write(writer =>
        {
            writer.WriteString("type", "value");
            writer.WriteString("code", MathFormatter.Code(value.WithoutConditions()));
            writer.WriteStartArray("conditions");
            foreach (var condition in value.Conditions)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", condition.Kind.ToString());
                writer.WriteString("subject", MathFormatter.Code(condition.Subject));
                writer.WriteString("lower", condition.Lower is null ? null : MathFormatter.Code(condition.Lower));
                writer.WriteBoolean("lowerInclusive", condition.LowerInclusive);
                writer.WriteString("upper", condition.Upper is null ? null : MathFormatter.Code(condition.Upper));
                writer.WriteBoolean("upperInclusive", condition.UpperInclusive);
                writer.WriteString("second", condition.Second is null ? null : MathFormatter.Code(condition.Second));
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
        });
    }
    public static MathValue DeserializeValue(string json, ComputationContext? context = null)
    {
        context ??= ComputationContext.Default;
        var scoped = context.Bind(context.Start());
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 256 });
        var root = document.RootElement; CheckHeader(root, "value");
        var options = new EvaluationOptions { Mode = CalculationMode.Symbolic };
        static bool UsesAnswer(SyntaxNode node) => node.Kind == SyntaxKind.Symbol && node.Text == "Ans" || node.Children.Any(UsesAnswer);
        MathValue Read(string code)
        {
            try
            {
                var parsed = MathEngine.Parse(code, context: scoped);
                // A stored value is self-contained; it cannot depend on a later Ans.
                if (UsesAnswer(parsed.Root)) throw new FormatException("A stored value cannot reference Ans.");
                return MathEngine.Evaluate(parsed, options, scoped).Value;
            }
            catch (MathException error) { throw new FormatException("Invalid stored expression.", error); }
        }
        Scalar? Optional(JsonElement element, string name)
        {
            var text = element.GetProperty(name).GetString();
            if (text is null) return null;
            var value = Read(text);
            return value.IsMatrix ? throw new FormatException("A condition needs scalar terms.") : value.Scalar;
        }
        var value = Read(root.GetProperty("code").GetString() ?? throw new FormatException("Missing stored expression."));
        var conditions = new List<Condition>();
        var list = root.GetProperty("conditions");
        if (list.ValueKind != JsonValueKind.Array) throw new FormatException("Conditions must be an array.");
        foreach (var item in list.EnumerateArray())
        {
            var subject = Optional(item, "subject") ?? throw new FormatException("Missing condition subject.");
            conditions.Add(item.GetProperty("kind").GetString() switch
            {
                "NonZero" => Condition.NonZero(subject),
                "Range" => Condition.Range(subject, Optional(item, "lower"), item.GetProperty("lowerInclusive").GetBoolean(), Optional(item, "upper"), item.GetProperty("upperInclusive").GetBoolean()),
                "NonNegativeInteger" => Condition.NonNegativeInteger(subject),
                "DoubleFactorialDomain" => Condition.DoubleFactorialDomain(subject),
                "Integer" => Condition.Integers(subject, Optional(item, "second") ?? throw new FormatException("Missing second integer.")),
                _ => throw new FormatException("Unknown condition kind.")
            });
        }
        return value.WithConditions(conditions);
    }
}
