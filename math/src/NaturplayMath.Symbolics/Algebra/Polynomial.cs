using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

/// <summary>An immutable sum of monomials with exact rational coefficients, sorted with the leading term first.</summary>
internal sealed class Polynomial
{
    internal readonly record struct Term(Monomial Monomial, Rational Coefficient);
    private readonly Term[] terms;
    internal IReadOnlyList<Term> Terms => terms;
    internal string Key { get; }
    internal static readonly Polynomial Zero = new([]);
    internal static readonly Polynomial One = Constant(Rational.One);
    private Polynomial(Term[] sorted)
    {
        terms = sorted;
        Key = sorted.Length == 0 ? "0" : string.Join("+", sorted.Select(t => t.Coefficient + (t.Monomial.Factors.Count == 0 ? "" : "*" + t.Monomial.Key)));
    }
    internal static Polynomial Constant(Rational value) => value.IsZero ? Zero : new([new(Monomial.One, value)]);
    internal static Polynomial FromTerms(IEnumerable<Term> raw)
    {
        var merged = new Dictionary<string, Term>(StringComparer.Ordinal);
        foreach (var term in raw)
        {
            var coefficient = merged.TryGetValue(term.Monomial.Key, out var old) ? old.Coefficient + term.Coefficient : term.Coefficient;
            merged[term.Monomial.Key] = new(term.Monomial, coefficient);
        }
        var result = merged.Values.Where(t => !t.Coefficient.IsZero).ToArray();
        Array.Sort(result, (a, b) => Monomial.Compare(a.Monomial, b.Monomial));
        return new(result);
    }
    internal bool IsZero => terms.Length == 0;
    internal Term Leading => terms[0];
    internal bool TryGetConstant(out Rational value)
    {
        value = terms.Length == 0 ? Rational.Zero : terms[0].Coefficient;
        return terms.Length == 0 || terms.Length == 1 && terms[0].Monomial.Factors.Count == 0;
    }
    internal Polynomial Scale(Rational factor) => new(terms.Select(t => new Term(t.Monomial, t.Coefficient * factor)).ToArray());
    internal IEnumerable<Atom> Atoms => terms.SelectMany(t => t.Monomial.Factors.Select(f => f.Atom));
    internal Monomial CommonMonomial() => terms.Skip(1).Aggregate(terms[0].Monomial, (g, t) => g.Gcd(t.Monomial));
}
