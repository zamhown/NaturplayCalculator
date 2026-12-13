using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

/// <summary>
/// An exact complex-valued scalar over real symbols, in normal form: an expanded numerator over a
/// primitive denominator with positive leading coefficient, common factors cancelled and simple
/// radical or imaginary denominators rationalized. Equal keys mean structurally equal normal forms.
/// </summary>
public sealed class Scalar : IEquatable<Scalar>
{
    internal Polynomial Numerator { get; }
    internal Polynomial Denominator { get; }
    internal string Key { get; }
    internal Scalar(Polynomial numerator, Polynomial denominator)
    {
        Numerator = numerator; Denominator = denominator;
        Key = denominator.TryGetConstant(out _) ? numerator.Key : "(" + numerator.Key + ")/(" + denominator.Key + ")";
    }
    public static Scalar Zero { get; } = new(Polynomial.Zero, Polynomial.One);
    public static Scalar One { get; } = new(Polynomial.One, Polynomial.One);
    public static Scalar I { get; } = new(Polynomial.FromTerms([new(Monomial.Of(Atom.I), Rational.One)]), Polynomial.One);
    public static Scalar Pi { get; } = new(Polynomial.FromTerms([new(Monomial.Of(Atom.Pi), Rational.One)]), Polynomial.One);
    public static Scalar E { get; } = new(Polynomial.FromTerms([new(Monomial.Of(Atom.E), Rational.One)]), Polynomial.One);
    public static Scalar FromRational(Rational value) => new(Polynomial.Constant(value), Polynomial.One);
    public static Scalar FromInteger(BigInteger value) => FromRational(new Rational(value));
    /// <summary>A real variable. Names are case-sensitive identifiers.</summary>
    public static Scalar Symbol(string name)
    {
        if (string.IsNullOrEmpty(name) || !(char.IsLetter(name[0]) || name[0] == '_') || name.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
            throw new ArgumentException("Use a nonempty identifier for a symbol.", nameof(name));
        return new(Polynomial.FromTerms([new(Monomial.Of(Atom.Symbol(name)), Rational.One)]), Polynomial.One);
    }
    public bool IsZero => Numerator.IsZero;
    /// <summary>An exact rational; a non-constant denominator is never rational in normal form.</summary>
    public bool TryGetRational(out Rational value)
    {
        value = default;
        return Denominator.TryGetConstant(out _) && Numerator.TryGetConstant(out value);
    }
    /// <summary>Exact a + bi with rational parts.</summary>
    public bool TryGetGaussian(out Rational real, out Rational imaginary)
    {
        real = imaginary = Rational.Zero;
        if (!Denominator.TryGetConstant(out _)) return false;
        foreach (var term in Numerator.Terms)
        {
            if (term.Monomial.Factors.Count == 0) real = term.Coefficient;
            else if (term.Monomial.Key == "i") imaginary = term.Coefficient;
            else return false;
        }
        return true;
    }
    internal IEnumerable<Atom> Atoms => Numerator.Atoms.Concat(Denominator.Atoms);
    /// <summary>Free symbols, including those inside function arguments.</summary>
    public IReadOnlyList<string> FreeSymbols => Array.AsReadOnly(Atoms.SelectMany(a => a.Kind == AtomKind.Symbol ? [a.Name]
        : a.Arguments.SelectMany(v => v.FreeSymbols)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    public bool IsConstant => Atoms.All(a => a.Kind != AtomKind.Symbol && a.Arguments.All(v => v.FreeSymbols.Count == 0));
    /// <summary>Provably real for all real values of the symbols, under the conditions recorded during evaluation.</summary>
    public bool IsRealValued => Atoms.All(a => a.IsReal);
    internal bool IsPositiveConstant => TryGetRational(out var value) ? value.Sign > 0 : Equals(E);
    public bool Equals(Scalar? other) => other is not null && Key == other.Key;
    public override bool Equals(object? obj) => obj is Scalar other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);
    public override string ToString() => Key;
}
