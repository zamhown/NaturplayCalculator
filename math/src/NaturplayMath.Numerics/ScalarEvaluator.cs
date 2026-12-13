using System.Numerics;
using NaturplayMath.Numbers;
using NaturplayMath.Symbolics;
namespace NaturplayMath.Numerics;

/// <summary>A rectangular enclosure with exact bounds. A missing imaginary part means the value is exactly real.</summary>
public sealed record ScalarEnclosure(RealInterval Real, RealInterval? Imaginary);

/// <summary>
/// Certified complex enclosures of exact scalars. Functions use principal branches; a value on a branch cut follows
/// arg ∈ (-π, π] and the principal square root applied to the defining logarithmic formulas. Odd roots are real roots.
/// </summary>
public static class ScalarEvaluator
{
    public static ScalarEnclosure Evaluate(Scalar value, Rational absoluteTolerance, int maxRefinements = 16, ComputationContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (absoluteTolerance.Sign <= 0) throw new ArgumentOutOfRangeException(nameof(absoluteTolerance));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRefinements);
        return EvaluateCore(value, absoluteTolerance, maxRefinements, (context ?? ComputationContext.Default).Start());
    }
    internal static ScalarEnclosure EvaluateCore(Scalar value, Rational target, int maxRefinements, ComputationSession session)
    {
        if (value.TryGetGaussian(out var re, out var im)) return new(RealInterval.Exact(re), im.IsZero ? null : RealInterval.Exact(im));
        int precision = checked((int)Math.Max(128, target.Denominator.GetBitLength() - target.Numerator.GetBitLength() + 64));
        if (value.Atoms.Any(a => a.Kind == AtomKind.Function)) precision = checked(precision + precision / 2 + 64);
        for (int attempt = 0; attempt < maxRefinements; attempt++)
        {
            session.Check();
            session.Report(attempt == 0 ? ComputationStage.Evaluating : ComputationStage.Refining, "complex enclosure", precision, attempt, maxRefinements, true);
            try
            {
                var box = new Evaluation(new BinaryKernel(precision, session), session).Scalar(value);
                var width = BigInteger.Max(box.Re.Width, box.Im?.Width ?? BigInteger.Zero);
                var achieved = width * target.Denominator; var requested = target.Numerator << precision;
                if (achieved <= requested) return new(box.Re.ToRational(), box.Im?.ToRational());
                precision = checked(precision + 2 * (int)Math.Max(32, achieved.GetBitLength() - requested.GetBitLength() + 16));
            }
            catch (RefinementNeededException error)
            {
                precision = Math.Max(checked(precision + precision / 2 + 64), error.RequiredPrecision ?? 0);
            }
        }
        throw new InsufficientPrecisionException("Could not certify the value within MaxRefinements; increase it or simplify the expression.");
    }

    private readonly record struct Box(BinaryInterval Re, BinaryInterval? Im);

    private sealed class Evaluation(BinaryKernel kernel, ComputationSession session)
    {
        private readonly Dictionary<string, Box> cache = new(StringComparer.Ordinal);
        private Box Real(BinaryInterval value) => new(value, null);
        private BinaryInterval Imag(Box value) => value.Im ?? kernel.Zero;
        private static bool IsZero(BinaryInterval value) => value.Lower.IsZero && value.Upper.IsZero;
        private Box Add(Box a, Box b) => new(a.Re + b.Re, a.Im is null && b.Im is null ? null : Imag(a) + Imag(b));
        private Box Negate(Box a) => new(-a.Re, a.Im is null ? null : -a.Im.Value);
        private Box Multiply(Box a, Box b) => a.Im is null && b.Im is null ? Real(a.Re * b.Re)
            : new(a.Re * b.Re - Imag(a) * Imag(b), a.Re * Imag(b) + Imag(a) * b.Re);
        private BinaryInterval Norm(Box value) => kernel.Pow(value.Re, 2) + kernel.Pow(Imag(value), 2);
        private Box Divide(Box a, Box b)
        {
            var denominator = b.Im is null ? b.Re : Norm(b);
            // Exact zeros are canonical and rejected symbolically, so an enclosure of zero only needs precision.
            if (denominator.ContainsZero) throw new RefinementNeededException();
            if (b.Im is null) return new(a.Re / denominator, a.Im is null ? null : a.Im.Value / denominator);
            var conjugate = new Box(b.Re, -b.Im!.Value);
            var product = Multiply(a, conjugate);
            return new(product.Re / denominator, Imag(product) / denominator);
        }
        private Box Times(Box a, BinaryInterval factor) => Multiply(a, Real(factor));
        private Box I => new(kernel.Zero, kernel.One);

        internal Box Scalar(Scalar value) => Divide(Polynomial(value.Numerator), Polynomial(value.Denominator));
        private Box Polynomial(Polynomial value)
        {
            var sum = Real(kernel.Zero);
            foreach (var term in value.Terms)
            {
                session.Check();
                var product = Real(kernel.From(term.Coefficient));
                foreach (var (atom, power) in term.Monomial.Factors) product = Multiply(product, Power(atom, power));
                sum = Add(sum, product);
            }
            return sum;
        }
        private Box Power(Atom atom, int power)
        {
            if (atom.Kind == AtomKind.Number)
            {
                // The magnitude b^n spans about n·|log2 b| bits; beyond the numeric budget it is a calculation limit.
                long magnitude = (long)power * (Math.Abs(atom.Base.Numerator.GetBitLength() - atom.Base.Denominator.GetBitLength()) + 1);
                if (magnitude > (long)session.Context.ExactBitLimit * 64) throw new CalculationBudgetExceededException();
                return Real(kernel.Pow(kernel.From(atom.Base), power));
            }
            var value = Atom(atom);
            if (value.Im is null) return Real(kernel.Pow(value.Re, power));
            var result = Real(kernel.One);
            for (int n = power; n > 0; n >>= 1)
            {
                if ((n & 1) != 0) result = Multiply(result, value);
                if (n > 1) value = Multiply(value, value);
            }
            return result;
        }
        private Box Atom(Atom atom)
        {
            if (cache.TryGetValue(atom.Key, out var cached)) return cached;
            var result = atom.Kind switch
            {
                AtomKind.Symbol => throw new UnboundSymbolException(atom.Name),
                AtomKind.Pi => Real(kernel.Pi()),
                AtomKind.E => Real(kernel.Exp(kernel.One)),
                AtomKind.Imaginary => I,
                AtomKind.Radical => Real(kernel.Sqrt(kernel.From(new Rational(atom.Radicand)))),
                _ => Function(atom)
            };
            cache[atom.Key] = result;
            return result;
        }
        private Box Function(Atom atom)
        {
            if (atom.Name == "rank") return Real(kernel.From(new Rational(Rank(atom.Arguments[0]))));
            var args = atom.Arguments.Select(a => Scalar(a.Scalar)).ToArray();
            var z = args[0];
            return atom.Name switch
            {
                "sqrt" => Sqrt(z),
                "root" => RealRoot(z, atom.Argument(1)),
                "pow" => Pow(z, args[1]),
                "ln" => Ln(z),
                "lg" => Divide(Ln(z), Real(kernel.Ln(kernel.From(new Rational(10))))),
                "log" => Divide(Ln(z), Ln(args[1])),
                "sin" or "cos" or "tan" => Trig(atom.Name, z),
                "asin" => Asin(z),
                "acos" => Add(Real(kernel.Pi().Divide(2)), Negate(Asin(z))),
                "atan" => z.Im is null ? Real(kernel.Atan(z.Re)) : Times(Multiply(I, Add(Ln(Add(Real(kernel.One), Negate(Multiply(I, z)))), Negate(Ln(Add(Real(kernel.One), Multiply(I, z)))))), kernel.From(new Rational(1, 2))),
                "sinh" or "cosh" or "tanh" => Hyperbolic(atom.Name, z),
                "asinh" => z.Im is null ? Real(kernel.Asinh(z.Re)) : Ln(Add(z, Sqrt(Add(Multiply(z, z), Real(kernel.One))))),
                "acosh" => Ln(Add(z, Multiply(Sqrt(Add(z, Real(kernel.One))), Sqrt(Add(z, Real(-kernel.One)))))),
                "atanh" => Times(Add(Ln(Add(Real(kernel.One), z)), Negate(Ln(Add(Real(kernel.One), Negate(z))))), kernel.From(new Rational(1, 2))),
                "abs" => Real(z.Im is null ? z.Re.Abs() : kernel.Sqrt(Norm(z))),
                "floor" or "ceil" => Real(Round(atom.Name, RealPart(z))),
                "mod" => Mod(RealPart(z), RealPart(args[1])),
                "re" => Real(z.Re),
                "im" => Real(Imag(z)),
                "conj" => new(z.Re, z.Im is null ? null : -z.Im.Value),
                // Remaining: arg. Discrete functions never keep a constant argument, and symbolic ones are unbound here.
                _ => Real(Argument(z))
            };
        }
        private BinaryInterval RealPart(Box value)
        {
            if (value.Im is null || IsZero(value.Im.Value)) return value.Re;
            if (!value.Im.Value.ContainsZero) throw new MathDomainException(MathErrorCode.RealRequired, "This operation requires a real argument.");
            throw new RefinementNeededException();
        }
        private Box Sqrt(Box z)
        {
            if (z.Im is not null) { var (re, im) = kernel.ComplexSqrt(z.Re, z.Im.Value); return new(re, im); }
            if (z.Re.Lower.Sign >= 0) return Real(kernel.Sqrt(z.Re));
            if (z.Re.Upper.Sign <= 0) return new(kernel.Zero, kernel.Sqrt(-z.Re));
            throw new RefinementNeededException();
        }
        private Box RealRoot(Box z, Scalar degree)
        {
            // Real roots are kept only for real-valued arguments, whose enclosures are real.
            degree.TryGetRational(out var n);
            if (z.Re.Lower.Sign >= 0) return Real(kernel.Root(z.Re, n.Numerator));
            if (z.Re.Upper.Sign <= 0) return Real(-kernel.Root(-z.Re, n.Numerator));
            throw new RefinementNeededException();
        }
        private Box Pow(Box basis, Box exponent)
        {
            if (basis.Im is null && exponent.Im is null && basis.Re.Lower.Sign > 0) return Real(kernel.Exp(exponent.Re * kernel.Ln(basis.Re)));
            var (re, im) = kernel.ComplexPow(basis.Re, Imag(basis), exponent.Re, Imag(exponent));
            return new(re, im);
        }
        private Box Ln(Box z)
        {
            if (z.Im is not null && !z.Im.Value.ContainsZero || z.Im is not null && !z.Re.ContainsZero && !IsZero(z.Im.Value))
                return new(kernel.Ln(kernel.Sqrt(Norm(z))), kernel.Atan2(z.Im.Value, z.Re));
            var x = RealPart(z);
            if (x.Lower.Sign > 0) return Real(kernel.Ln(x));
            if (x.Upper.Sign < 0) return new(kernel.Ln(-x), kernel.Pi());
            throw new RefinementNeededException();
        }
        private Box Trig(string name, Box z)
        {
            Box sin, cos;
            if (z.Im is null) { var (s, c) = kernel.SinCos(z.Re); sin = Real(s); cos = Real(c); }
            else
            {
                var (s, c) = kernel.SinCos(z.Re);
                var (sinh, cosh) = SinhCosh(z.Im.Value);
                sin = new(s * cosh, c * sinh); cos = new(c * cosh, -(s * sinh));
            }
            return name == "sin" ? sin : name == "cos" ? cos : Divide(sin, cos);
        }
        private (BinaryInterval Sinh, BinaryInterval Cosh) SinhCosh(BinaryInterval x)
        {
            var up = kernel.Exp(x); var down = kernel.Exp(-x);
            return ((up - down).Divide(2), (up + down).Divide(2));
        }
        private Box Hyperbolic(string name, Box z)
        {
            if (z.Im is null)
            {
                if (name == "tanh") return Real(kernel.Tanh(z.Re));
                var (sinh, cosh) = SinhCosh(z.Re);
                return Real(name == "sinh" ? sinh : cosh);
            }
            var (s, c) = kernel.SinCos(z.Im.Value);
            var (sh, ch) = SinhCosh(z.Re);
            var sinhBox = new Box(sh * c, ch * s); var coshBox = new Box(ch * c, sh * s);
            return name == "sinh" ? sinhBox : name == "cosh" ? coshBox : Divide(sinhBox, coshBox);
        }
        private Box Asin(Box z)
        {
            if (z.Im is null)
            {
                var x = z.Re;
                if (x.Lower >= -kernel.Scale && x.Upper <= kernel.Scale) return Real(kernel.Asin(x));
                if (x.Lower > kernel.Scale || x.Upper < -kernel.Scale)
                {
                    // |x| > 1: asin(x) = sign(x)(π/2 - i ln(|x| + √(x²-1))).
                    var magnitude = x.Abs();
                    var imaginary = -kernel.Ln(magnitude + kernel.Sqrt(kernel.Pow(magnitude, 2) - kernel.One));
                    var box = new Box(kernel.Pi().Divide(2), imaginary);
                    return x.Lower.Sign > 0 ? box : Negate(box);
                }
                throw new RefinementNeededException();
            }
            // asin(z) = -i ln(iz + √(1 - z²)).
            return Multiply(new Box(kernel.Zero, -kernel.One), Ln(Add(Multiply(I, z), Sqrt(Add(Real(kernel.One), Negate(Multiply(z, z)))))));
        }
        private BinaryInterval Round(string name, BinaryInterval x)
        {
            BigInteger Units(BigInteger value) => name == "floor" ? value >> kernel.Precision : name == "ceil" ? -((-value) >> kernel.Precision) : value / kernel.Scale;
            var low = Units(x.Lower); var high = Units(x.Upper);
            if (low != high) throw new RefinementNeededException();
            return kernel.From(new Rational(low));
        }
        private Box Mod(BinaryInterval a, BinaryInterval b)
        {
            if (b.ContainsZero) throw new RefinementNeededException();
            var quotient = Round("trunc", a / b);
            return Real(a - b * quotient);
        }
        private BinaryInterval Argument(Box z)
        {
            if (z.Im is not null && !IsZero(z.Im.Value)) return kernel.Atan2(z.Im.Value, z.Re);
            if (z.Re.Lower.Sign > 0) return kernel.Zero;
            if (z.Re.Upper.Sign < 0) return kernel.Pi();
            throw new RefinementNeededException();
        }
        /// <summary>Exact elimination: a zero is a canonical zero, a pivot is certified nonzero by its enclosure.</summary>
        private int Rank(MathValue matrix)
        {
            var algebra = new ScalarAlgebra(session);
            var rows = Enumerable.Range(0, matrix.Rows).Select(r => Enumerable.Range(0, matrix.Columns).Select(c => matrix[r, c]).ToArray()).ToList();
            bool? NonZero(Scalar value)
            {
                if (value.IsZero) return false;
                var box = Scalar(value);
                return !box.Re.ContainsZero || box.Im is not null && !box.Im.Value.ContainsZero ? true : null;
            }
            int rank = 0;
            for (int column = 0; column < matrix.Columns && rank < rows.Count; column++)
            {
                session.Check();
                int pivot = -1; bool undecided = false;
                for (int r = rank; r < rows.Count && pivot < 0; r++)
                {
                    var decision = NonZero(rows[r][column]);
                    if (decision == true) pivot = r; else undecided |= decision is null;
                }
                if (pivot < 0)
                {
                    if (undecided) throw new RefinementNeededException();
                    continue;
                }
                (rows[rank], rows[pivot]) = (rows[pivot], rows[rank]);
                for (int r = rank + 1; r < rows.Count; r++)
                {
                    var factor = algebra.Divide(rows[r][column], rows[rank][column]);
                    for (int c = column; c < matrix.Columns; c++) rows[r][c] = algebra.Subtract(rows[r][c], algebra.Multiply(factor, rows[rank][c]));
                }
                rank++;
            }
            return rank;
        }
    }
}
