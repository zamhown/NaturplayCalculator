using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

internal sealed partial class ValueAlgebra
{
    /// <summary>Exact a + bi with rational parts; matrices of these use O(n³) elimination instead of symbolic expansion.</summary>
    private readonly record struct Gaussian(Rational Re, Rational Im)
    {
        internal bool IsZero => Re.IsZero && Im.IsZero;
        public static Gaussian operator -(Gaussian a, Gaussian b) => new(a.Re - b.Re, a.Im - b.Im);
        public static Gaussian operator *(Gaussian a, Gaussian b) => new(a.Re * b.Re - a.Im * b.Im, a.Re * b.Im + a.Im * b.Re);
        public static Gaussian operator /(Gaussian a, Gaussian b)
        {
            var norm = b.Re * b.Re + b.Im * b.Im;
            return new((a.Re * b.Re + a.Im * b.Im) / norm, (a.Im * b.Re - a.Re * b.Im) / norm);
        }
    }
    private Scalar ToScalar(Gaussian value) => S.Add(S.Constant(value.Re), S.Multiply(S.Constant(value.Im), Scalar.I));
    private static Gaussian[,]? Exact(MathValue matrix)
    {
        var result = new Gaussian[matrix.Rows, matrix.Columns];
        for (int r = 0; r < matrix.Rows; r++)
            for (int c = 0; c < matrix.Columns; c++)
            {
                if (!matrix[r, c].TryGetGaussian(out var re, out var im)) return null;
                result[r, c] = new(re, im);
            }
        return result;
    }
    /// <summary>Gauss–Jordan elimination with exact pivots. Returns the rank; the determinant is valid for square input.</summary>
    private int Eliminate(Gaussian[,] a, Gaussian[,]? augmented, out Gaussian determinant)
    {
        int rows = a.GetLength(0), columns = a.GetLength(1), rank = 0;
        determinant = new(Rational.One, Rational.Zero);
        void Swap(Gaussian[,] m, int x, int y) { for (int c = 0; c < m.GetLength(1); c++) (m[x, c], m[y, c]) = (m[y, c], m[x, c]); }
        void Combine(Gaussian[,] m, int target, int source, Gaussian factor) { for (int c = 0; c < m.GetLength(1); c++) m[target, c] -= factor * m[source, c]; }
        for (int column = 0; column < columns && rank < rows; column++)
        {
            Session.Check();
            int pivot = rank;
            while (pivot < rows && a[pivot, column].IsZero) pivot++;
            if (pivot == rows) { determinant = default; continue; }
            if (pivot != rank)
            {
                Swap(a, pivot, rank); if (augmented is not null) Swap(augmented, pivot, rank);
                determinant = new(-determinant.Re, -determinant.Im);
            }
            var value = a[rank, column];
            determinant *= value;
            var inverse = new Gaussian(Rational.One, Rational.Zero) / value;
            for (int c = 0; c < columns; c++) a[rank, c] *= inverse;
            if (augmented is not null) for (int c = 0; c < augmented.GetLength(1); c++) augmented[rank, c] *= inverse;
            for (int r = 0; r < rows; r++)
            {
                if (r == rank || a[r, column].IsZero) continue;
                var factor = a[r, column];
                Combine(a, r, rank, factor); if (augmented is not null) Combine(augmented, r, rank, factor);
            }
            rank++;
        }
        return rank;
    }
    internal Scalar Determinant(MathValue matrix)
    {
        RequireSquare(matrix);
        if (Exact(matrix) is { } exact) { Eliminate(exact, null, out var determinant); return ToScalar(determinant); }
        return Berkowitz(matrix.Rows, (r, c) => matrix[r, c]);
    }
    /// <summary>Division-free characteristic polynomial (Samuelson–Berkowitz); no symbolic pivot needs to be nonzero.</summary>
    private Scalar Berkowitz(int n, Func<int, int, Scalar> a)
    {
        var coefficients = new[] { Scalar.One, S.Negate(a(n - 1, n - 1)) };
        for (int k = n - 2; k >= 0; k--)
        {
            int m = n - k - 1;
            var toeplitz = new Scalar[m + 2];
            toeplitz[0] = Scalar.One; toeplitz[1] = S.Negate(a(k, k));
            var vector = Enumerable.Range(k + 1, m).Select(r => a(r, k)).ToArray();
            for (int j = 2; j < m + 2; j++)
            {
                Session.Check();
                var dot = Scalar.Zero;
                for (int i = 0; i < m; i++) dot = S.Add(dot, S.Multiply(a(k, k + 1 + i), vector[i]));
                toeplitz[j] = S.Negate(dot);
                if (j == m + 1) break;
                var product = new Scalar[m];
                for (int r = 0; r < m; r++)
                {
                    product[r] = Scalar.Zero;
                    for (int i = 0; i < m; i++) product[r] = S.Add(product[r], S.Multiply(a(k + 1 + r, k + 1 + i), vector[i]));
                }
                vector = product;
            }
            var next = new Scalar[m + 2];
            for (int i = 0; i < m + 2; i++)
            {
                var sum = Scalar.Zero;
                for (int j = 0; j <= Math.Min(i, m); j++) sum = S.Add(sum, S.Multiply(toeplitz[i - j], coefficients[j]));
                next[i] = sum;
            }
            coefficients = next;
        }
        return n % 2 == 0 ? coefficients[n] : S.Negate(coefficients[n]);
    }
    private static MathException Singular() => Error(MathErrorCode.SingularMatrix, "The matrix is not invertible.");
    internal MathValue Inverse(MathValue matrix)
    {
        RequireSquare(matrix);
        int n = matrix.Rows;
        if (Exact(matrix) is { } exact)
        {
            var augmented = new Gaussian[n, n];
            for (int i = 0; i < n; i++) augmented[i, i] = new(Rational.One, Rational.Zero);
            if (Eliminate(exact, augmented, out _) < n) throw Singular();
            return MathValue.Matrix(n, n, Enumerable.Range(0, n * n).Select(i => ToScalar(augmented[i / n, i % n])).ToArray());
        }
        // Adjugate over the determinant keeps the single genuine condition det ≠ 0.
        var determinant = Berkowitz(n, (r, c) => matrix[r, c]);
        if (determinant.IsZero) throw Singular();
        if (!determinant.IsConstant) Require(Condition.NonZero(determinant));
        var cells = new Scalar[n * n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                var minor = n == 1 ? Scalar.One : Berkowitz(n - 1, (r, c) => matrix[r < i ? r : r + 1, c < j ? c : c + 1]);
                cells[j * n + i] = S.Divide((i + j) % 2 == 0 ? minor : S.Negate(minor), determinant);
            }
        return MathValue.Matrix(n, n, cells);
    }
    private Scalar Rank(MathValue value)
    {
        if (!value.IsMatrix)
            return value.Scalar.TryGetGaussian(out _, out _) ? value.Scalar.IsZero ? Scalar.Zero : Scalar.One : Atom("rank", value.Scalar);
        if (Exact(value) is { } exact) return Q(Eliminate(exact, null, out _));
        // A symbolic pivot cannot be classified exactly; the rank stays unevaluated.
        return S.FromAtom(Symbolics.Atom.Function("rank", value.WithoutConditions()));
    }
    private MathValue Multiply(MathValue a, MathValue b)
    {
        if (a.Columns != b.Rows) throw Error(MathErrorCode.MatrixProductMismatch, "The column count of the left matrix differs from the row count of the right matrix.");
        var cells = new Scalar[a.Rows * b.Columns];
        for (int r = 0; r < a.Rows; r++)
            for (int c = 0; c < b.Columns; c++)
            {
                Session.Check();
                var sum = Scalar.Zero;
                for (int k = 0; k < a.Columns; k++) sum = S.Add(sum, S.Multiply(a[r, k], b[k, c]));
                cells[r * b.Columns + c] = sum;
            }
        return MathValue.Matrix(a.Rows, b.Columns, cells);
    }
    private MathValue MatrixPower(MathValue matrix, Scalar exponent)
    {
        if (!exponent.TryGetRational(out var r) || !r.IsInteger) throw Error(MathErrorCode.InvalidMatrixExponent, "A matrix power needs an exact integer exponent.");
        RequireSquare(matrix);
        if (BigInteger.Abs(r.Numerator) > 1_000_000) throw new CalculationBudgetExceededException();
        var factor = r.Sign < 0 ? Inverse(matrix) : matrix;
        var result = Identity(matrix, Scalar.One);
        for (var n = BigInteger.Abs(r.Numerator); n > 0; n >>= 1)
        {
            if (!n.IsEven) result = Multiply(result, factor);
            if (n > 1) factor = Multiply(factor, factor);
        }
        // As with A*B, a 1×1 product of two or more factors is a scalar; A^1, A^0 and A^-1 keep their shape.
        return result.Rows == 1 && BigInteger.Abs(r.Numerator) >= 2 ? MathValue.From(result.Entries[0]) : result;
    }
}
