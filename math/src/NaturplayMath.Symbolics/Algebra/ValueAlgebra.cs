using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

/// <summary>
/// Calculator semantics on exact values. A scalar added to or subtracted from a square matrix means cI;
/// a 1×1 matrix product is a scalar; Abs of a matrix is its determinant; statistics use conjugate moments.
/// Conditions met during evaluation accumulate here and are attached to the final value by the caller.
/// </summary>
internal sealed partial class ValueAlgebra(ComputationSession session)
{
    internal ScalarAlgebra S { get; } = new(session);
    private ComputationSession Session => S.Session;
    private readonly Dictionary<string, Condition> conditions = new(StringComparer.Ordinal);
    internal IEnumerable<Condition> Conditions => conditions.Values;
    internal static MathException Error(MathErrorCode code, string message) => new MathDomainException(code, message);
    /// <summary>Decides exact conditions at once; undecidable ones are kept with the result.</summary>
    internal void Require(Condition condition)
    {
        // c·Π aᵏ ≠ 0 holds exactly when every factor is nonzero; N/D ≠ 0 reduces to N ≠ 0.
        var subject = condition.Subject;
        if (condition.Kind == ConditionKind.NonZero && (subject.Numerator.Terms.Count == 1 && (subject.Numerator.Leading.Monomial.Factors.Count > 1
            || subject.Numerator.Leading.Monomial.Factors.Count == 1 && (subject.Numerator.Leading.Monomial.Factors[0].Power > 1 || !subject.Numerator.Leading.Coefficient.IsOne))
            || !subject.Denominator.TryGetConstant(out _)))
        {
            if (!subject.Denominator.TryGetConstant(out _)) { NonZero(new Scalar(subject.Numerator, Polynomial.One)); return; }
            foreach (var (atom, _) in subject.Numerator.Leading.Monomial.Factors) NonZero(S.FromAtom(atom));
            return;
        }
        switch (condition.Decide())
        {
            case true: return;
            case false: throw condition.Violation();
            default: conditions.TryAdd(condition.Key, condition); return;
        }
    }
    private void NonZero(Scalar value)
    {
        if (value.IsZero) throw Error(MathErrorCode.DivisionByZero, "Division by zero is undefined.");
        if (!value.IsConstant) Require(Condition.NonZero(value));
    }
    internal MathValue Negate(MathValue value) => Map(value, S.Negate);
    private static MathValue Map(MathValue value, Func<Scalar, Scalar> map)
        => value.IsMatrix ? MathValue.Matrix(value.Rows, value.Columns, value.Entries.Select(map).ToArray()) : MathValue.From(map(value.Scalar));
    internal MathValue Matrix(int rows, int columns, IReadOnlyList<MathValue> cells)
    {
        if (cells.Any(c => c.IsMatrix)) throw Error(MathErrorCode.MatrixNotSupported, "A matrix entry must be a scalar.");
        return MathValue.Matrix(rows, columns, cells.Select(c => c.Scalar).ToArray());
    }
    internal MathValue Binary(string operation, MathValue left, MathValue right)
    {
        Session.Check();
        if (left.IsMatrix || right.IsMatrix) return MatrixBinary(operation, left, right);
        var x = left.Scalar; var y = right.Scalar;
        return MathValue.From(operation switch
        {
            "+" => S.Add(x, y),
            "-" => S.Subtract(x, y),
            "*" => S.Multiply(x, y),
            "/" => Divide(x, y),
            "^" => Power(x, y),
            "mod" => Mod(x, y),
            "ncr" => Choose(x, y, true),
            "npr" => Choose(x, y, false),
            "yroot" => Root(x, y),
            _ => throw new InvalidOperationException("Unknown operator " + operation + ".")
        });
    }
    internal Scalar Divide(Scalar x, Scalar y) { NonZero(y); return S.Divide(x, y); }
    internal Scalar Power(Scalar basis, Scalar exponent)
    {
        if (exponent.TryGetRational(out var r) && r.Sign < 0) NonZero(basis);
        return Pow(basis, exponent);
    }
    private MathValue MatrixBinary(string operation, MathValue a, MathValue b)
    {
        switch (operation)
        {
            case "+" or "-":
                if (!a.IsMatrix) a = Identity(b, a.Scalar); else if (!b.IsMatrix) b = Identity(a, b.Scalar);
                if (a.Rows != b.Rows || a.Columns != b.Columns) throw Error(MathErrorCode.MatrixDimensionMismatch, "The matrices do not have the same shape.");
                return MathValue.Matrix(a.Rows, a.Columns, a.Entries.Select((x, i) => operation == "+" ? S.Add(x, b.Entries[i]) : S.Subtract(x, b.Entries[i])).ToArray());
            case "*":
                if (!a.IsMatrix) return Map(b, c => S.Multiply(a.Scalar, c));
                if (!b.IsMatrix) return Map(a, c => S.Multiply(c, b.Scalar));
                var product = Multiply(a, b);
                return product.Rows == 1 && product.Columns == 1 ? MathValue.From(product.Entries[0]) : product;
            case "/":
                if (b.IsMatrix) throw Error(a.IsMatrix ? MathErrorCode.MatrixDivision : MathErrorCode.DivisionByMatrix, "Division by a matrix is not defined.");
                NonZero(b.Scalar);
                return Map(a, c => S.Divide(c, b.Scalar));
            case "^":
                if (b.IsMatrix) throw Error(MathErrorCode.InvalidMatrixExponent, "A matrix cannot be an exponent.");
                return MatrixPower(a, b.Scalar);
            default: throw Error(MathErrorCode.MatrixNotSupported, "This operation is not defined for matrices.");
        }
    }
    private static MathValue Identity(MathValue square, Scalar diagonal)
    {
        RequireSquare(square);
        return MathValue.Matrix(square.Rows, square.Columns, Enumerable.Range(0, square.Rows * square.Columns)
            .Select(i => i / square.Columns == i % square.Columns ? diagonal : Scalar.Zero).ToArray());
    }
    private static void RequireSquare(MathValue matrix)
    {
        if (matrix.Rows != matrix.Columns) throw Error(MathErrorCode.MatrixNotSquare, "The matrix is not square.");
    }
    internal static MathValue Transpose(MathValue value) => !value.IsMatrix ? value : MathValue.Matrix(value.Columns, value.Rows,
        Enumerable.Range(0, value.Rows * value.Columns).Select(i => value[i % value.Rows, i / value.Rows]).ToArray());

    /// <summary>Single-argument calculator functions. log of a 1×2 row means (value, base).</summary>
    internal MathValue Apply(string name, MathValue argument)
    {
        Session.Check();
        return name switch
        {
            "transpose" => Transpose(argument),
            "E" => MathValue.From(Mean(argument.Entries)),
            "D" => MathValue.From(argument.IsMatrix ? Variance(argument.Entries) : Scalar.Zero),
            "cov" or "rho" => MathValue.From(Covariance(argument, name == "rho")),
            "det" => MathValue.From(argument.IsMatrix ? Determinant(argument) : argument.Scalar),
            "abs" when argument.IsMatrix => MathValue.From(Determinant(argument)),
            "rank" => MathValue.From(Rank(argument)),
            "log" when argument.IsMatrix && argument.Rows == 1 && argument.Columns == 2 => MathValue.From(Log(argument[0, 0], argument[0, 1])),
            "log" => MathValue.From(Function("lg", argument.Scalar)),
            _ => MathValue.From(Function(name, argument.Scalar))
        };
    }
    private Scalar Mean(IReadOnlyList<Scalar> values) => S.Divide(values.Aggregate(Scalar.Zero, S.Add), Scalar.FromInteger(values.Count));
    private Scalar Moment(IReadOnlyList<Scalar> x, IReadOnlyList<Scalar> y)
    {
        var mx = Mean(x); var my = Mean(y);
        return Mean(x.Select((v, i) => S.Multiply(S.Subtract(v, mx), Conjugate(S.Subtract(y[i], my)))).ToArray());
    }
    /// <summary>Population variance E|X-μ|², real and nonnegative for complex data as well.</summary>
    private Scalar Variance(IReadOnlyList<Scalar> values) => Moment(values, values);
    private Scalar Covariance(MathValue data, bool correlation)
    {
        if (!data.IsMatrix || data.Rows != 2) throw Error(MathErrorCode.InvalidStatisticsData, "Covariance needs a matrix with an X row and a Y row.");
        var x = Enumerable.Range(0, data.Columns).Select(c => data[0, c]).ToArray();
        var y = Enumerable.Range(0, data.Columns).Select(c => data[1, c]).ToArray();
        var covariance = Moment(x, y);
        return correlation ? Divide(covariance, S.Multiply(Sqrt(Variance(x)), Sqrt(Variance(y)))) : covariance;
    }
}
