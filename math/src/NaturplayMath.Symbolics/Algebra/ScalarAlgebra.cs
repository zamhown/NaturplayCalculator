using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

/// <summary>Exact arithmetic in normal form: expanded numerator and denominator, cancelled and rationalized.</summary>
internal sealed class ScalarAlgebra(ComputationSession session)
{
    internal ComputationSession Session { get; } = session;
    private int TermLimit => Session.Context.TermLimit;
    private int BitLimit => Session.Context.ExactBitLimit;
    internal static long Bits(Rational value) => Math.Max(value.Numerator.GetBitLength(), value.Denominator.GetBitLength());
    private Rational Check(Rational value) => Bits(value) > BitLimit ? throw new CalculationBudgetExceededException() : value;
    private Polynomial Limit(Polynomial value) => value.Terms.Count > TermLimit ? throw new CalculationBudgetExceededException() : value;

    internal Polynomial Add(Polynomial a, Polynomial b) { Session.Check(); return Limit(Polynomial.FromTerms(a.Terms.Concat(b.Terms))); }
    internal Polynomial Multiply(Polynomial a, Polynomial b)
    {
        var result = new List<Polynomial.Term>();
        foreach (var x in a.Terms)
            foreach (var y in b.Terms)
            {
                Session.Check();
                result.AddRange(Normalize(x.Monomial.Multiply(y.Monomial), Check(x.Coefficient * y.Coefficient)).Terms);
            }
        return Limit(Polynomial.FromTerms(result));
    }
    /// <summary>Applies i² = -1, √a·√b = √(ab), √p² = p and |v|² = v² for real v; expands small exact powers.</summary>
    internal Polynomial Normalize(Monomial monomial, Rational coefficient)
    {
        var kept = new List<(Atom Atom, int Power)>();
        var expanded = Polynomial.One; bool expandedUsed = false;
        BigInteger radical = BigInteger.One;
        foreach (var (atom, power) in monomial.Factors)
        {
            switch (atom.Kind)
            {
                case AtomKind.Imaginary:
                    if (power % 4 >= 2) coefficient = -coefficient;
                    if (power % 2 == 1) kept.Add((atom, 1));
                    break;
                case AtomKind.Radical:
                    // √n^(2h) = n^h; a power too large to expand stays exact as a number atom.
                    int half = power / 2;
                    if (half * (long)atom.Radicand.GetBitLength() <= BitLimit) coefficient = Check(coefficient * new Rational(BigInteger.Pow(atom.Radicand, half)));
                    else kept.Add((Atom.Number(new Rational(atom.Radicand)), half));
                    if (power % 2 == 1) radical *= atom.Radicand;
                    break;
                case AtomKind.Number when power * Bits(atom.Base) <= BitLimit:
                    coefficient = Check(coefficient * atom.Base.Pow(power, Session));
                    break;
                case AtomKind.Function when power >= 2 && atom.Name is "sqrt" or "abs" && atom.Argument().Denominator.TryGetConstant(out _)
                    && (atom.Name == "sqrt" || atom.Argument().IsRealValued):
                    var radicand = atom.Argument().Numerator;
                    expanded = Multiply(expanded, Pow(radicand, atom.Name == "sqrt" ? power / 2 : power - power % 2)); expandedUsed = true;
                    if (power % 2 == 1) kept.Add((atom, 1));
                    break;
                default: kept.Add((atom, power)); break;
            }
        }
        if (!radical.IsOne)
        {
            var (outside, inside) = SquareFree(radical);
            // Distinct squarefree radicands never multiply to a square, so a radical remains.
            coefficient = Check(coefficient * new Rational(outside));
            kept.Add((Atom.Radical(inside), 1));
        }
        var term = Polynomial.FromTerms([new(Monomial.From(kept), coefficient)]);
        return expandedUsed ? Multiply(term, expanded) : term;
    }
    /// <summary>n = outside²·inside with inside squarefree; bounded trial division followed by an exact square test.</summary>
    internal (BigInteger Outside, BigInteger Inside) SquareFree(BigInteger value)
    {
        BigInteger outside = 1;
        for (int p = 2; p <= 65536 && (BigInteger)p * p <= value; p++)
        {
            if (p % 1024 == 0) Session.Check();
            var square = (BigInteger)p * p;
            while (value % square == 0) { value /= square; outside *= p; }
        }
        var root = IntegerMath.SqrtFloor(value, Session);
        return root * root == value ? (outside * root, BigInteger.One) : (outside, value);
    }
    internal Polynomial Pow(Polynomial value, int exponent)
    {
        if (value.Terms.Count == 1)
        {
            var term = value.Leading;
            if (!term.Coefficient.Abs().IsOne && Bits(term.Coefficient) * (long)exponent > BitLimit) throw new CalculationBudgetExceededException();
            var monomial = Monomial.From(term.Monomial.Factors.Select(f => (f.Atom, Checked(f.Power, exponent))));
            return Normalize(monomial, term.Coefficient.Pow(exponent, Session));
        }
        // An expanded k-term power has up to C(n+k-1, k-1) terms; reject before doing the work.
        BigInteger estimate = 1;
        for (int i = 1; i < value.Terms.Count && estimate <= TermLimit; i++) estimate = estimate * (exponent + i) / i;
        if (estimate > TermLimit) throw new CalculationBudgetExceededException();
        var result = Polynomial.One; var factor = value;
        for (int n = exponent; n > 0; n >>= 1)
        {
            if ((n & 1) != 0) result = Multiply(result, factor);
            if (n > 1) factor = Multiply(factor, factor);
        }
        return result;
    }
    private static int Checked(int power, int exponent)
    {
        long product = (long)power * exponent;
        return product > int.MaxValue ? throw new CalculationBudgetExceededException() : (int)product;
    }
    private Polynomial Renormalize(Polynomial value)
        => Limit(Polynomial.FromTerms(value.Terms.SelectMany(t => Normalize(t.Monomial, t.Coefficient).Terms)));
    private static Polynomial DivideMonomial(Polynomial value, Monomial divisor)
        => Polynomial.FromTerms(value.Terms.Select(t => { t.Monomial.TryDivide(divisor, out var q); return new Polynomial.Term(q, t.Coefficient); }));

    /// <summary>Exact leading-term division; succeeds only when the remainder is zero.</summary>
    internal bool TryDivide(Polynomial dividend, Polynomial divisor, out Polynomial quotient)
    {
        quotient = Polynomial.Zero;
        var remainder = dividend;
        while (!remainder.IsZero)
        {
            Session.Check();
            if (!remainder.Leading.Monomial.TryDivide(divisor.Leading.Monomial, out var monomial)) { quotient = Polynomial.Zero; return false; }
            var part = Polynomial.FromTerms([new(monomial, remainder.Leading.Coefficient / divisor.Leading.Coefficient)]);
            quotient = Add(quotient, part);
            remainder = Add(remainder, Multiply(divisor, part).Scale(-Rational.One));
        }
        return true;
    }
    /// <summary>Cancels the GCD in Q[t] when both sides use one free atom without reduction rules; otherwise null.</summary>
    internal (Polynomial Numerator, Polynomial Denominator)? CancelUnivariate(Polynomial a, Polynomial b)
    {
        var atoms = a.Atoms.Concat(b.Atoms).DistinctBy(x => x.Key).ToArray();
        if (atoms.Length != 1 || atoms[0].Kind is not (AtomKind.Symbol or AtomKind.Pi or AtomKind.E)
            && !(atoms[0].Kind == AtomKind.Function && atoms[0].Name is not ("sqrt" or "abs"))) return null;
        var t = atoms[0];
        Rational[] Dense(Polynomial p)
        {
            var result = new Rational[(int)p.Leading.Monomial.Degree + 1];
            foreach (var term in p.Terms) result[term.Monomial.PowerOf(t)] = term.Coefficient;
            return result;
        }
        var x = Dense(a); var y = Dense(b);
        if (x.Length > 65 || y.Length > 65) return null;
        var (u, v) = (x, y);
        while (v.Length > 0) { Session.Check(); (u, v) = (v, DivideDense(u, v).Remainder); }
        if (u.Length == 1) return null;
        // u divides both exactly, so the quotients need no remainder check.
        Polynomial Reduced(Rational[] p) => Polynomial.FromTerms(DivideDense(p, u).Quotient.Select((c, i) => new Polynomial.Term(Monomial.Of(t, i), c)));
        return (Reduced(x), Reduced(y));
    }
    private static (Rational[] Quotient, Rational[] Remainder) DivideDense(Rational[] p, Rational[] d)
    {
        var r = (Rational[])p.Clone();
        var q = new Rational[Math.Max(0, p.Length - d.Length + 1)];
        for (int shift = p.Length - d.Length; shift >= 0; shift--)
        {
            q[shift] = r[shift + d.Length - 1] / d[^1];
            for (int i = 0; i < d.Length; i++) r[shift + i] -= q[shift] * d[i];
        }
        int length = Math.Min(r.Length, d.Length - 1);
        while (length > 0 && r[length - 1].IsZero) length--;
        return (q, r[..length]);
    }

    internal Scalar Constant(Rational value) => new(Polynomial.Constant(value), Polynomial.One);
    internal Scalar FromAtom(Atom atom, int power = 1) => new(Normalize(Monomial.Of(atom, power), Rational.One), Polynomial.One);
    internal Scalar Add(Scalar a, Scalar b)
    {
        if (a.Denominator.Key == b.Denominator.Key) return Create(Add(a.Numerator, b.Numerator), a.Denominator);
        return Create(Add(Multiply(a.Numerator, b.Denominator), Multiply(b.Numerator, a.Denominator)), Multiply(a.Denominator, b.Denominator));
    }
    internal Scalar Negate(Scalar a) => new(a.Numerator.Scale(-Rational.One), a.Denominator);
    internal Scalar Subtract(Scalar a, Scalar b) => Add(a, Negate(b));
    internal Scalar Multiply(Scalar a, Scalar b) => Create(Multiply(a.Numerator, b.Numerator), Multiply(a.Denominator, b.Denominator));
    internal Scalar Divide(Scalar a, Scalar b) => Create(Multiply(a.Numerator, b.Denominator), Multiply(a.Denominator, b.Numerator));
    internal Scalar Pow(Scalar value, BigInteger exponent)
    {
        Session.Check();
        if (exponent.IsZero) return Scalar.One;
        if (value.IsZero) return exponent.Sign < 0 ? throw new MathDomainException(MathErrorCode.DivisionByZero, "Division by zero is undefined.") : Scalar.Zero;
        if (value.TryGetRational(out var number))
        {
            if (number.Abs().IsOne) return number.Sign < 0 && !exponent.IsEven ? Constant(-Rational.One) : Scalar.One;
            if (Bits(number) * BigInteger.Abs(exponent) <= BitLimit) return Constant(number.Pow(exponent, Session));
            if (BigInteger.Abs(exponent) > int.MaxValue) throw new CalculationBudgetExceededException();
            // The exact power is kept as a number atom; its digits are produced only when approximated.
            var power = new Scalar(Polynomial.FromTerms([new(Monomial.Of(Atom.Number(number.Abs()), (int)BigInteger.Abs(exponent)),
                number.Sign < 0 && !exponent.IsEven ? -Rational.One : Rational.One)]), Polynomial.One);
            return exponent.Sign < 0 ? Divide(Scalar.One, power) : power;
        }
        if (BigInteger.Abs(exponent) > int.MaxValue) throw new CalculationBudgetExceededException();
        int n = (int)BigInteger.Abs(exponent);
        var numerator = Pow(value.Numerator, n); var denominator = Pow(value.Denominator, n);
        return exponent.Sign < 0 ? Create(denominator, numerator) : Create(numerator, denominator);
    }

    internal Scalar Create(Polynomial numerator, Polynomial denominator)
    {
        Session.Check();
        if (denominator.IsZero) throw new MathDomainException(MathErrorCode.DivisionByZero, "Division by zero is undefined.");
        if (numerator.IsZero) return Scalar.Zero;
        if (denominator.TryGetConstant(out var constant)) return new(numerator.Scale(Rational.One / constant), Polynomial.One);
        var common = numerator.CommonMonomial().Gcd(denominator.CommonMonomial());
        if (common.Factors.Count != 0)
        {
            numerator = Renormalize(DivideMonomial(numerator, common)); denominator = Renormalize(DivideMonomial(denominator, common));
            if (denominator.TryGetConstant(out constant)) return new(numerator.Scale(Rational.One / constant), Polynomial.One);
        }
        if (TryDivide(numerator, denominator, out var exact)) return new(exact, Polynomial.One);
        // Exact division failed, so a cancelled denominator still has positive degree.
        if (CancelUnivariate(numerator, denominator) is { } reduced) (numerator, denominator) = reduced;
        if (Conjugate(denominator) is Polynomial conjugate) return Create(Multiply(numerator, conjugate), Multiply(denominator, conjugate));
        BigInteger lcm = 1, content = 0;
        foreach (var term in numerator.Terms.Concat(denominator.Terms)) lcm = lcm / BigInteger.GreatestCommonDivisor(lcm, term.Coefficient.Denominator) * term.Coefficient.Denominator;
        foreach (var term in numerator.Terms.Concat(denominator.Terms)) content = BigInteger.GreatestCommonDivisor(content, term.Coefficient.Numerator * (lcm / term.Coefficient.Denominator));
        var factor = new Rational(denominator.Leading.Coefficient.Sign * lcm, content);
        return new(numerator.Scale(factor), denominator.Scale(factor));
    }
    /// <summary>A factor that clears radicals and i from a one-term denominator, or a binomial whose conjugate product is constant.</summary>
    private Polynomial? Conjugate(Polynomial denominator)
    {
        static bool Clearable(Atom atom) => atom.Kind is AtomKind.Radical or AtomKind.Imaginary
            || atom.Kind == AtomKind.Function && atom.Name == "sqrt" && atom.Argument().Denominator.TryGetConstant(out _);
        if (denominator.Terms.Count == 1)
        {
            var radicals = denominator.Leading.Monomial.Factors.Where(f => Clearable(f.Atom)).Select(f => (f.Atom, 1)).ToArray();
            return radicals.Length == 0 ? null : Polynomial.FromTerms([new(Monomial.From(radicals), Rational.One)]);
        }
        if (denominator.Terms.Count != 2) return null;
        var first = Polynomial.FromTerms([denominator.Terms[0]]); var second = Polynomial.FromTerms([denominator.Terms[1]]);
        var difference = Add(Multiply(first, first), Multiply(second, second).Scale(-Rational.One));
        return difference.TryGetConstant(out var value) && !value.IsZero ? Add(first, second.Scale(-Rational.One)) : null;
    }
}
