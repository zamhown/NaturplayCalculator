using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

internal sealed partial class ValueAlgebra
{
    private Scalar Atom(string name, params Scalar[] args) => S.FromAtom(Symbolics.Atom.Function(name, args.Select(a => MathValue.From(a)).ToArray()));
    private Scalar Q(long numerator, long denominator = 1) => S.Constant(new Rational(numerator, denominator));
    private int BitLimit => Session.Context.ExactBitLimit;
    private static MathException Undefined() => new MathDomainException("The result is undefined.");
    private static MathException IntegerRequired() => Error(MathErrorCode.IntegerRequired, "This operation requires integers in its supported range.");

    internal Scalar Function(string name, Scalar x) => name switch
    {
        "sqrt" => Sqrt(x),
        "abs" => Abs(x),
        "exp" => Pow(Scalar.E, x),
        "ln" => Ln(x),
        "lg" => Lg(x),
        "sin" or "cos" or "tan" => Trig(name, x),
        "asin" or "acos" or "atan" => InverseTrig(name, x),
        "sinh" or "cosh" or "tanh" or "asinh" or "acosh" or "atanh" => Hyperbolic(name, x),
        "floor" or "ceil" => Round(name, x),
        "fact" or "dfact" => Factorial(x, name == "dfact"),
        "conj" => Conjugate(x),
        "re" or "im" => Part(x, name == "im"),
        "arg" => Argument(x),
        _ => throw new InvalidOperationException("Unknown function " + name + ".")
    };
    /// <summary>Real symbolic arguments of a real function must lie in its real domain; others only avoid the singularity.</summary>
    private void PositiveDomain(Scalar x)
    {
        if (!x.IsConstant) Require(x.IsRealValued ? Condition.Range(x, Scalar.Zero, false, null, false) : Condition.NonZero(x));
    }
    private static bool TrySingleAtom(Scalar x, out Atom atom, out int power)
    {
        atom = null!; power = 0;
        if (x.Numerator.Terms.Count != 1 || !x.Denominator.TryGetConstant(out _) || !x.Numerator.Leading.Coefficient.IsOne
            || x.Numerator.Leading.Monomial.Factors.Count != 1) return false;
        (atom, power) = x.Numerator.Leading.Monomial.Factors[0];
        return true;
    }

    internal Scalar Sqrt(Scalar x)
    {
        if (x.TryGetRational(out var r))
        {
            if (r.IsZero) return Scalar.Zero;
            var (outside, inside) = S.SquareFree(BigInteger.Abs(r.Numerator) * r.Denominator);
            var root = S.Multiply(S.Constant(new Rational(outside, r.Denominator)), inside.IsOne ? Scalar.One : S.FromAtom(Symbolics.Atom.Radical(inside)));
            return r.Sign < 0 ? S.Multiply(Scalar.I, root) : root;
        }
        if (x.TryGetGaussian(out var a, out var b) && Sqrt(S.Constant(a * a + b * b)).TryGetRational(out var modulus))
        {
            // Principal root: Re = √((|z|+a)/2) >= 0, Im has the sign of b.
            var im = Sqrt(S.Constant((modulus - a) / new Rational(2)));
            return S.Add(Sqrt(S.Constant((modulus + a) / new Rational(2))), S.Multiply(b.Sign > 0 ? Scalar.I : S.Negate(Scalar.I), im));
        }
        if (!x.Denominator.TryGetConstant(out _) || x.TryGetGaussian(out _, out _)) return Atom("sqrt", x);
        if (x.Numerator.Terms.Count > 1)
        {
            BigInteger lcm = 1, gcd = 0;
            foreach (var t in x.Numerator.Terms) lcm = lcm / BigInteger.GreatestCommonDivisor(lcm, t.Coefficient.Denominator) * t.Coefficient.Denominator;
            foreach (var t in x.Numerator.Terms) gcd = BigInteger.GreatestCommonDivisor(gcd, t.Coefficient.Numerator * (lcm / t.Coefficient.Denominator));
            var content = new Rational(gcd, lcm);
            return content.IsOne ? Atom("sqrt", x) : S.Multiply(Sqrt(S.Constant(content)), Atom("sqrt", new Scalar(x.Numerator.Scale(Rational.One / content), Polynomial.One)));
        }
        // √(c·Π aᵏ): even powers of real factors leave the root (as |a|), together with √|c|.
        var term = x.Numerator.Leading;
        var outsideFactor = Scalar.One; var remaining = new List<(Atom Atom, int Power)>(); bool extracted = false;
        foreach (var (atom, k) in term.Monomial.Factors)
        {
            if (!atom.IsReal || k < 2) { remaining.Add((atom, k)); continue; }
            extracted = true;
            int half = k / 2;
            var factor = atom.IsPositive || atom.Name == "abs" || half % 2 == 0 ? S.FromAtom(atom, half)
                : S.Multiply(Abs(S.FromAtom(atom)), S.FromAtom(atom, half - 1));
            outsideFactor = S.Multiply(outsideFactor, factor);
            if (k % 2 == 1) remaining.Add((atom, 1));
        }
        if (!extracted && term.Coefficient.Abs().IsOne) return Atom("sqrt", x);
        var rest = new Scalar(Polynomial.FromTerms([new(Monomial.From(remaining), new Rational(term.Coefficient.Sign))]), Polynomial.One);
        return S.Multiply(S.Multiply(Sqrt(S.Constant(term.Coefficient.Abs())), outsideFactor), Sqrt(rest));
    }

    internal Scalar Abs(Scalar x)
    {
        if (x.TryGetGaussian(out var a, out var b)) return b.IsZero ? S.Constant(a.Abs()) : Sqrt(S.Constant(a * a + b * b));
        if (x.Numerator.Terms.Count == 1 && x.Denominator.Terms.Count == 1) return S.Divide(AbsTerm(x.Numerator.Leading), AbsTerm(x.Denominator.Leading));
        return Atom("abs", x.Numerator.Leading.Coefficient.Sign < 0 ? S.Negate(x) : x);
    }
    private Scalar AbsTerm(Polynomial.Term term)
    {
        var result = S.Constant(term.Coefficient.Abs());
        foreach (var (atom, k) in term.Monomial.Factors)
        {
            if (atom.Kind == AtomKind.Imaginary) continue;
            var factor = atom.IsPositive || atom.Name == "abs" || atom.IsReal && k % 2 == 0 ? S.FromAtom(atom, k) : S.Pow(Atom("abs", S.FromAtom(atom)), k);
            result = S.Multiply(result, factor);
        }
        return result;
    }

    private Scalar Ln(Scalar x)
    {
        if (x.TryGetGaussian(out var a, out var b))
        {
            if (a.IsZero && b.IsZero) throw Undefined();
            if (b.IsZero) return a.IsOne ? Scalar.Zero : a.Sign > 0 ? Atom("ln", x) : S.Add(Ln(S.Constant(-a)), S.Multiply(Scalar.I, Scalar.Pi));
            if (a.IsZero) return S.Add(Ln(S.Constant(b.Abs())), S.Multiply(S.Constant(new Rational(b.Sign, 2)), S.Multiply(Scalar.I, Scalar.Pi)));
            return Atom("ln", x);
        }
        if (TrySingleAtom(x, out var atom, out var power))
        {
            if (atom.Kind == AtomKind.E) return Q(power);
            if (atom.Kind == AtomKind.Function && atom.Name == "pow" && power == 1 && atom.Argument().Equals(Scalar.E) && atom.Argument(1).IsRealValued) return atom.Argument(1);
        }
        PositiveDomain(x);
        return Atom("ln", x);
    }
    private static bool PowerOfTen(BigInteger value, out int power)
    {
        power = 0;
        while (value > 1 && value % 10 == 0) { value /= 10; power++; }
        return value.IsOne;
    }
    private Scalar Lg(Scalar x)
    {
        if (x.TryGetRational(out var r))
        {
            if (r.IsZero) throw Undefined();
            if (r.Sign < 0) return S.Add(Lg(S.Constant(-r)), S.Divide(S.Multiply(Scalar.I, Scalar.Pi), Ln(Q(10))));
            if (PowerOfTen(r.Numerator, out var n) && PowerOfTen(r.Denominator, out var d)) return Q(n - d);
            return Atom("lg", x);
        }
        PositiveDomain(x);
        return Atom("lg", x);
    }
    private Scalar Log(Scalar x, Scalar basis)
    {
        if (basis.TryGetRational(out var b))
        {
            if (b.IsZero) throw Undefined();
            if (b.IsOne) throw Error(MathErrorCode.DivisionByZero, "A logarithm base of one is undefined.");
            if (b == new Rational(10)) return Lg(x);
            if (x.TryGetRational(out var v) && v.Sign > 0 && b.Sign > 0 && ExactLog(v, b) is Rational exponent) return S.Constant(exponent);
        }
        if (x.IsZero) throw Undefined();
        PositiveDomain(x);
        if (!basis.IsConstant) { PositiveDomain(basis); Require(Condition.NonZero(S.Subtract(basis, Scalar.One))); }
        return Atom("log", x, basis);
    }
    /// <summary>k with b^k = v exactly, for an integer k or the reciprocal of an integer; otherwise null.</summary>
    private Rational? ExactLog(Rational value, Rational basis)
    {
        if (value.IsOne) return Rational.Zero;
        int sign = (value > Rational.One) == (basis > Rational.One) ? 1 : -1;
        var v = value > Rational.One ? value : value.Reciprocal(); var s = basis > Rational.One ? basis : basis.Reciprocal();
        Rational? Search(Rational power, Rational target)
        {
            var p = power;
            for (int k = 1; p <= target && ScalarAlgebra.Bits(p) <= ScalarAlgebra.Bits(target) + 1; k++, p *= power)
            {
                Session.Check();
                if (p == target) return new Rational(k);
            }
            return null;
        }
        if (Search(s, v) is Rational up) return up * new Rational(sign);
        return Search(v, s) is Rational down ? down.Reciprocal() * new Rational(sign) : null;
    }

    private Scalar Root(Scalar x, Scalar degree)
    {
        NonZero(degree);
        if (degree.TryGetRational(out var n) && n.IsInteger && !n.Numerator.IsEven)
        {
            if (n.Sign < 0) return Divide(Scalar.One, Root(x, S.Negate(degree)));
            if (x.TryGetRational(out var r)) return r.Sign < 0 ? S.Negate(Pow(S.Constant(-r), S.Constant(n.Reciprocal()))) : Pow(x, S.Constant(n.Reciprocal()));
            // The real odd root, not the principal power, for real arguments.
            if (x.IsRealValued) return n.IsOne ? x : Atom("root", x, degree);
        }
        return Pow(x, Divide(Scalar.One, degree));
    }

    internal Scalar Pow(Scalar basis, Scalar exponent)
    {
        Session.Check();
        if (exponent.TryGetRational(out var r))
        {
            if (r.IsInteger) return S.Pow(basis, r.Numerator);
            var whole = S.Pow(basis, r.Floor());
            return basis.IsZero ? Scalar.Zero : S.Multiply(whole, FractionalPower(basis, r - new Rational(r.Floor())));
        }
        if (basis.Equals(Scalar.E)) return Exponential(exponent);
        if (basis.TryGetRational(out var b))
        {
            if (b.IsOne) return Scalar.One;
            if (b.IsZero && !exponent.IsConstant && exponent.IsRealValued) { Require(Condition.Range(exponent, Scalar.Zero, false, null, false)); return Scalar.Zero; }
        }
        return Atom("pow", basis, exponent);
    }
    /// <summary>b^f for 0 &lt; f &lt; 1 and b ≠ 0, using the principal branch.</summary>
    private Scalar FractionalPower(Scalar basis, Rational fraction)
    {
        if (fraction.Denominator == 2) return Sqrt(basis);
        if (basis.TryGetRational(out var r))
        {
            var q = fraction.Denominator;
            var n = IntegerMath.RootFloor(BigInteger.Abs(r.Numerator), q, Session); var d = IntegerMath.RootFloor(r.Denominator, q, Session);
            if (BigInteger.Pow(n, (int)q) == BigInteger.Abs(r.Numerator) && BigInteger.Pow(d, (int)q) == r.Denominator)
            {
                var magnitude = S.Constant(new Rational(n, d).Pow(fraction.Numerator, Session));
                if (r.Sign > 0) return magnitude;
                if ((fraction * new Rational(12)).IsInteger) return S.Multiply(magnitude, UnitCircle(fraction));
            }
        }
        return Atom("pow", basis, S.Constant(fraction));
    }
    private Scalar Exponential(Scalar exponent)
    {
        if (exponent.Denominator.TryGetConstant(out _))
        {
            // e^(a + rπi) = e^a (cos rπ + i sin rπ) for the angles with exact values.
            var turn = exponent.Numerator.Terms.Where(t => t.Monomial.Key == "i*π").Select(t => t.Coefficient).FirstOrDefault();
            if (!turn.IsZero && (turn * new Rational(12)).IsInteger)
                return S.Multiply(UnitCircle(turn), Pow(Scalar.E, new Scalar(Polynomial.FromTerms(exponent.Numerator.Terms.Where(t => t.Monomial.Key != "i*π")), Polynomial.One)));
        }
        if (TrySingleAtom(exponent, out var atom, out var power) && power == 1 && atom.Kind == AtomKind.Function && atom.Name == "ln") return atom.Argument();
        return Atom("pow", Scalar.E, exponent);
    }
    private Scalar UnitCircle(Rational turn)
    {
        int k = (int)(((turn * new Rational(12)).Numerator % 24 + 24) % 24);
        return S.Add(Sine((k + 6) % 24), S.Multiply(Scalar.I, Sine(k)));
    }
    private Scalar Sine(int twelfths)
    {
        bool negative = twelfths >= 12; int k = twelfths % 12; if (k > 6) k = 12 - k;
        var value = k switch
        {
            0 => Scalar.Zero,
            1 => S.Divide(S.Subtract(Sqrt(Q(6)), Sqrt(Q(2))), Q(4)),
            2 => Q(1, 2),
            3 => S.Divide(Sqrt(Q(2)), Q(2)),
            4 => S.Divide(Sqrt(Q(3)), Q(2)),
            5 => S.Divide(S.Add(Sqrt(Q(6)), Sqrt(Q(2))), Q(4)),
            _ => Scalar.One
        };
        return negative ? S.Negate(value) : value;
    }
    private Scalar Trig(string name, Scalar x)
    {
        Rational? multiple = x.IsZero ? Rational.Zero : TrySingleTerm(x, "π", out var c) ? c : null;
        if (multiple is Rational m && (m * new Rational(12)).IsInteger)
        {
            int k = (int)(((m * new Rational(12)).Numerator % 24 + 24) % 24);
            var sine = Sine(k); var cosine = Sine((k + 6) % 24);
            return name == "sin" ? sine : name == "cos" ? cosine : S.Divide(sine, cosine);
        }
        if (TrySingleAtom(x, out var atom, out var power) && power == 1 && atom.Kind == AtomKind.Function && atom.Name == "a" + name) return atom.Argument();
        if (name == "tan" && !x.IsConstant) Require(Condition.NonZero(Atom("cos", x)));
        return Atom(name, x);
    }
    private static bool TrySingleTerm(Scalar x, string monomial, out Rational coefficient)
    {
        coefficient = Rational.Zero;
        if (x.Numerator.Terms.Count != 1 || !x.Denominator.TryGetConstant(out _) || x.Numerator.Leading.Monomial.Key != monomial) return false;
        coefficient = x.Numerator.Leading.Coefficient;
        return true;
    }
    private Scalar InverseTrig(string name, Scalar x)
    {
        // Exact values: sine of π/6, π/4, π/3, π/2 and tangent of π/6, π/4, π/3.
        var table = name == "atan"
            ? new[] { (Scalar.Zero, Rational.Zero), (S.Divide(Sqrt(Q(3)), Q(3)), new Rational(1, 6)), (Scalar.One, new Rational(1, 4)), (Sqrt(Q(3)), new Rational(1, 3)) }
            : new[] { (Scalar.Zero, Rational.Zero), (Q(1, 2), new Rational(1, 6)), (S.Divide(Sqrt(Q(2)), Q(2)), new Rational(1, 4)),
                (S.Divide(Sqrt(Q(3)), Q(2)), new Rational(1, 3)), (Scalar.One, new Rational(1, 2)) };
        foreach (var (value, multiple) in table)
        {
            int sign = value.Equals(x) ? 1 : S.Negate(value).Equals(x) ? -1 : 0;
            if (sign == 0) continue;
            var angle = multiple * new Rational(sign);
            return S.Multiply(S.Constant(name == "acos" ? new Rational(1, 2) - angle : angle), Scalar.Pi);
        }
        if (name != "atan" && !x.IsConstant && x.IsRealValued) Require(Condition.Range(x, Q(-1), true, Scalar.One, true));
        return Atom(name, x);
    }
    private Scalar Hyperbolic(string name, Scalar x)
    {
        if (x.TryGetRational(out var r))
        {
            if (r.IsZero && name is not ("cosh" or "acosh")) return Scalar.Zero;
            if (r.IsZero && name == "cosh" || r.IsOne && name == "acosh") return r.IsZero ? Scalar.One : Scalar.Zero;
            if (name == "atanh" && r.Abs().IsOne) throw Undefined();
        }
        if (!x.IsConstant && x.IsRealValued && name is "acosh" or "atanh")
            Require(name == "acosh" ? Condition.Range(x, Scalar.One, true, null, false) : Condition.Range(x, Q(-1), false, Scalar.One, false));
        return Atom(name, x);
    }
    private Scalar Round(string name, Scalar x)
    {
        if (!x.TryGetGaussian(out var a, out var b)) return Atom(name, x);
        if (!b.IsZero) throw Error(MathErrorCode.RealRequired, "This operation requires a real argument.");
        return S.Constant(new Rational(name == "floor" ? a.Floor() : a.Ceiling()));
    }
    private Scalar Factorial(Scalar x, bool twice)
    {
        if (!x.IsConstant)
        {
            Require(twice ? Condition.DoubleFactorialDomain(x) : Condition.NonNegativeInteger(x));
            return Atom(twice ? "dfact" : "fact", x);
        }
        if (!x.TryGetRational(out var r) || !r.IsInteger || r.Sign < 0 && (!twice || r.Numerator.IsEven)) throw IntegerRequired();
        var n = r.Numerator;
        if ((twice ? n / 2 : n) * n.GetBitLength() > BitLimit) throw new CalculationBudgetExceededException();
        return twice ? S.Constant(Combinatorics.DoubleFactorial(n, Session)) : S.Constant(new Rational(Combinatorics.Factorial(n, false, Session)));
    }
    private Scalar Choose(Scalar n, Scalar k, bool combination)
    {
        if (!n.IsConstant || !k.IsConstant)
        {
            Require(Condition.Integers(n, k));
            Require(Condition.Range(k, Scalar.Zero, true, n, true));
            return Atom(combination ? "ncr" : "npr", n, k);
        }
        if (!n.TryGetRational(out var a) || !k.TryGetRational(out var b) || !a.IsInteger || !b.IsInteger || b.Sign < 0 || b > a) throw IntegerRequired();
        var count = combination ? BigInteger.Min(b.Numerator, a.Numerator - b.Numerator) : b.Numerator;
        if (count * a.Numerator.GetBitLength() > BitLimit) throw new CalculationBudgetExceededException();
        return S.Constant(new Rational(combination ? Combinatorics.Choose(a.Numerator, b.Numerator, Session) : Combinatorics.Permute(a.Numerator, b.Numerator, Session)));
    }
    private Scalar Mod(Scalar a, Scalar b)
    {
        NonZero(b);
        if (!a.TryGetGaussian(out var x, out var xi) || !b.TryGetGaussian(out var y, out var yi)) return Atom("mod", a, b);
        if (!xi.IsZero || !yi.IsZero) throw Error(MathErrorCode.RealRequired, "This operation requires real arguments.");
        return S.Constant(x - y * new Rational((x / y).Truncate()));
    }
    private static bool Conjugable(Scalar x) => x.Atoms.All(a => a.Kind == AtomKind.Imaginary || a.IsReal);
    internal Scalar Conjugate(Scalar x)
    {
        if (x.IsRealValued) return x;
        if (!Conjugable(x)) return Atom("conj", x);
        Scalar Flip(Polynomial p) => new(Polynomial.FromTerms(p.Terms.Select(t => t.Monomial.PowerOf(Symbolics.Atom.I) == 1 ? new Polynomial.Term(t.Monomial, -t.Coefficient) : t)), Polynomial.One);
        return S.Divide(Flip(x.Numerator), Flip(x.Denominator));
    }
    private Scalar Part(Scalar x, bool imaginary)
    {
        if (x.IsRealValued) return imaginary ? Scalar.Zero : x;
        if (!Conjugable(x)) return Atom(imaginary ? "im" : "re", x);
        var conjugate = Conjugate(x);
        return imaginary ? S.Divide(S.Subtract(x, conjugate), S.Multiply(Q(2), Scalar.I)) : S.Divide(S.Add(x, conjugate), Q(2));
    }
    private Scalar Argument(Scalar x)
    {
        if (x.TryGetGaussian(out var a, out var b))
        {
            if (a.IsZero && b.IsZero) throw Undefined();
            if (b.IsZero) return a.Sign > 0 ? Scalar.Zero : Scalar.Pi;
            if (a.IsZero) return S.Multiply(S.Constant(new Rational(b.Sign, 2)), Scalar.Pi);
        }
        else if (!x.IsConstant && x.IsRealValued) Require(Condition.NonZero(x));
        return Atom("arg", x);
    }
}
