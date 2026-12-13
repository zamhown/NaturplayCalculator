namespace NaturplayMath.Symbolics;

/// <summary>A product of atoms with positive machine-integer powers, sorted by atom key.</summary>
internal sealed class Monomial
{
    private readonly (Atom Atom, int Power)[] factors;
    internal IReadOnlyList<(Atom Atom, int Power)> Factors => factors;
    internal long Degree { get; }
    internal string Key { get; }
    internal static readonly Monomial One = new([]);
    private Monomial((Atom Atom, int Power)[] sorted)
    {
        factors = sorted;
        Degree = sorted.Sum(f => (long)f.Power);
        Key = string.Join("*", sorted.Select(f => f.Power == 1 ? f.Atom.Key : f.Atom.Key + "^" + f.Power));
    }
    internal static Monomial Of(Atom atom, int power = 1) => power == 0 ? One : new([(atom, power)]);
    internal static Monomial From(IEnumerable<(Atom Atom, int Power)> items)
    {
        var merged = new SortedDictionary<string, (Atom Atom, int Power)>(StringComparer.Ordinal);
        foreach (var (atom, power) in items)
        {
            int total = merged.TryGetValue(atom.Key, out var old) ? Checked(old.Power, power) : power;
            if (total == 0) merged.Remove(atom.Key); else merged[atom.Key] = (atom, total);
        }
        return merged.Count == 0 ? One : new(merged.Values.ToArray());
    }
    private static int Checked(int a, int b)
    {
        long sum = (long)a + b;
        return sum > int.MaxValue ? throw new CalculationBudgetExceededException() : (int)sum;
    }
    internal Monomial Multiply(Monomial other) => other.factors.Length == 0 ? this : factors.Length == 0 ? other : From(factors.Concat(other.factors));
    internal int PowerOf(Atom atom)
    {
        foreach (var factor in factors) if (factor.Atom.Key == atom.Key) return factor.Power;
        return 0;
    }
    internal bool TryDivide(Monomial divisor, out Monomial quotient)
    {
        quotient = One;
        foreach (var factor in divisor.factors) if (PowerOf(factor.Atom) < factor.Power) return false;
        quotient = From(factors.Concat(divisor.factors.Select(f => (f.Atom, -f.Power))));
        return true;
    }
    internal Monomial Gcd(Monomial other) => From(factors.Where(f => other.PowerOf(f.Atom) > 0).Select(f => (f.Atom, Math.Min(f.Power, other.PowerOf(f.Atom)))));
    /// <summary>Graded lexicographic order over atom keys; a monomial order, so leading-term division terminates.</summary>
    internal static int Compare(Monomial a, Monomial b)
    {
        int degree = b.Degree.CompareTo(a.Degree);
        if (degree != 0) return degree;
        int i = 0, j = 0;
        while (i < a.factors.Length && j < b.factors.Length)
        {
            int key = StringComparer.Ordinal.Compare(a.factors[i].Atom.Key, b.factors[j].Atom.Key);
            if (key != 0) return key;
            int power = b.factors[j].Power.CompareTo(a.factors[i].Power);
            if (power != 0) return power;
            i++; j++;
        }
        return (b.factors.Length - j).CompareTo(a.factors.Length - i);
    }
}
