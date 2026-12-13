using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

public enum ConditionKind { NonZero, Range, NonNegativeInteger, DoubleFactorialDomain, Integer }

/// <summary>A restriction on real symbols under which an exact result is valid. Conditions survive later use of the value.</summary>
public sealed class Condition : IEquatable<Condition>
{
    public ConditionKind Kind { get; }
    public Scalar Subject { get; }
    /// <summary>Range bounds; a missing bound is unbounded.</summary>
    public Scalar? Lower { get; }
    public bool LowerInclusive { get; }
    public Scalar? Upper { get; }
    public bool UpperInclusive { get; }
    /// <summary>The second integer of an <see cref="ConditionKind.Integer"/> pair.</summary>
    public Scalar? Second { get; }
    internal string Key { get; }
    private Condition(ConditionKind kind, Scalar subject, Scalar? lower = null, bool lowerInclusive = false, Scalar? upper = null, bool upperInclusive = false, Scalar? second = null)
    {
        Kind = kind; Subject = subject; Lower = lower; LowerInclusive = lowerInclusive; Upper = upper; UpperInclusive = upperInclusive; Second = second;
        Key = kind + ":" + subject.Key + "|" + lower?.Key + (lowerInclusive ? "[" : "(") + "|" + upper?.Key + (upperInclusive ? "]" : ")") + "|" + second?.Key;
    }
    /// <summary>s ≠ 0 and -s ≠ 0 are one condition; the subject is stored with a positive leading coefficient.</summary>
    public static Condition NonZero(Scalar subject) => new(ConditionKind.NonZero,
        subject.Numerator.IsZero || subject.Numerator.Leading.Coefficient.Sign > 0 ? subject : new Scalar(subject.Numerator.Scale(-Rational.One), subject.Denominator));
    public static Condition Range(Scalar subject, Scalar? lower, bool lowerInclusive, Scalar? upper, bool upperInclusive)
    {
        if (lower is null && upper is null) throw new ArgumentException("A range needs at least one bound.");
        return new(ConditionKind.Range, subject, lower, lower is not null && lowerInclusive, upper, upper is not null && upperInclusive);
    }
    public static Condition NonNegativeInteger(Scalar subject) => new(ConditionKind.NonNegativeInteger, subject);
    /// <summary>n ∈ {-1, -3, -5, ...} ∪ {0, 1, 2, ...}, the domain of the double factorial.</summary>
    public static Condition DoubleFactorialDomain(Scalar subject) => new(ConditionKind.DoubleFactorialDomain, subject);
    public static Condition Integers(Scalar first, Scalar second) => new(ConditionKind.Integer, first, second: second);
    internal IEnumerable<Scalar> Scalars => new[] { Subject, Lower, Upper, Second }.OfType<Scalar>();
    /// <summary>True or false when decidable from exact rational values; otherwise null.</summary>
    internal bool? Decide()
    {
        if (Kind == ConditionKind.NonZero && Subject.TryGetGaussian(out var re, out var im)) return !re.IsZero || !im.IsZero;
        var values = new List<Rational>();
        foreach (var scalar in Scalars)
        {
            if (!scalar.TryGetGaussian(out var real, out var imaginary)) return null;
            if (!imaginary.IsZero) return false;
            values.Add(real);
        }
        var x = values[0];
        return Kind switch
        {
            ConditionKind.Range => (Lower is null || (LowerInclusive ? x >= values[1] : x > values[1]))
                && (Upper is null || (UpperInclusive ? x <= values[^1] : x < values[^1])),
            ConditionKind.NonNegativeInteger => x.IsInteger && x.Sign >= 0,
            ConditionKind.DoubleFactorialDomain => x.IsInteger && (x.Sign >= 0 || !x.Numerator.IsEven),
            _ => values.All(v => v.IsInteger)
        };
    }
    internal MathException Violation() => Kind switch
    {
        ConditionKind.NonZero => new MathDomainException(MathErrorCode.DivisionByZero, "Division by zero is undefined."),
        ConditionKind.Range => new MathDomainException("The value is outside the domain of the function."),
        _ => new MathDomainException(MathErrorCode.IntegerRequired, "This operation requires integers in its supported range.")
    };
    public bool Equals(Condition? other) => other is not null && Key == other.Key;
    public override bool Equals(object? obj) => obj is Condition other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);
}
