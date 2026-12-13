using System;
using System.Text.Json.Nodes;
using NaturplayMath.Calculation;
using NaturplayMath.Serialization;
using NaturplayMath.Symbolics;
using Xunit;
using static NaturplayMath.Tests.Engine.EngineSemanticsTests;

namespace NaturplayMath.Tests.Serialization;

/// <summary>History stores exact values: the Naturplay code and structured conditions, never display text.</summary>
public class ValueSerializationTests
{
    [Theory]
    [InlineData("(x^2-1)/(x-1)")]
    [InlineData("ln(x)+arccos(y)+arth(z)")]
    [InlineData("n!+m!!+(k nCr j)")]
    [InlineData("(1,a,,b,1)^-1")]
    [InlineData("2^1000000000+sqrt(-8)+e^(i*pi/3)")]
    [InlineData("sin(10)")]
    public void ExactValuesAndConditionsRoundTrip(string input)
    {
        var value = Exact(input, radians: false).Value;
        Assert.Equal(value, MathJson.DeserializeValue(MathJson.Serialize(value)));
    }

    [Fact]
    public void MalformedValuesAreRejected()
    {
        var json = JsonNode.Parse(MathJson.Serialize(Exact("ln(x)").Value))!;
        Assert.Throws<ArgumentNullException>(() => MathJson.Serialize((MathValue)null!));
        foreach (var (path, replacement) in new (string, JsonNode?)[] { ("code", null), ("type", "expression"), ("conditions", null) })
        {
            var candidate = json.DeepClone(); candidate[path] = replacement;
            Assert.ThrowsAny<FormatException>(() => MathJson.DeserializeValue(candidate.ToJsonString()));
        }
        var badKind = json.DeepClone(); badKind["conditions"]![0]!["kind"] = "Alien";
        Assert.ThrowsAny<FormatException>(() => MathJson.DeserializeValue(badKind.ToJsonString()));
        var badCode = json.DeepClone(); badCode["code"] = "1+";
        Assert.ThrowsAny<FormatException>(() => MathJson.DeserializeValue(badCode.ToJsonString()));
        var matrixSubject = json.DeepClone(); matrixSubject["conditions"]![0]!["subject"] = "(1,2)";
        Assert.ThrowsAny<FormatException>(() => MathJson.DeserializeValue(matrixSubject.ToJsonString()));
    }
}

public class ValueSerializationBoundaryTests
{
    [Fact]
    public void ConditionsNeedTheirParts()
    {
        var context = new ComputationContext();
        var integer = MathValue.From(Scalar.One, [Condition.Integers(Scalar.Symbol("n"), Scalar.One)]);
        Assert.Equal(integer, MathJson.DeserializeValue(MathJson.Serialize(integer), context));
        var json = JsonNode.Parse(MathJson.Serialize(integer))!;
        var noSecond = json.DeepClone(); noSecond["conditions"]![0]!["second"] = null;
        Assert.Throws<FormatException>(() => MathJson.DeserializeValue(noSecond.ToJsonString()));
        var noSubject = json.DeepClone(); noSubject["conditions"]![0]!["subject"] = null;
        Assert.Throws<FormatException>(() => MathJson.DeserializeValue(noSubject.ToJsonString()));
    }
}
