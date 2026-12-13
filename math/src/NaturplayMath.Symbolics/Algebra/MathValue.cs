namespace NaturplayMath.Symbolics;

/// <summary>An exact scalar or matrix together with the conditions under which it is valid.</summary>
public sealed class MathValue : IEquatable<MathValue>
{
    private readonly Scalar? scalar;
    private readonly Scalar[]? cells;
    public bool IsMatrix => cells is not null;
    public int Rows { get; }
    public int Columns { get; }
    public IReadOnlyList<Condition> Conditions { get; }
    internal string Key { get; }
    private MathValue(Scalar? scalar, Scalar[]? cells, int rows, int columns, IEnumerable<Condition>? conditions)
    {
        this.scalar = scalar; this.cells = cells; Rows = rows; Columns = columns;
        Conditions = Array.AsReadOnly((conditions ?? []).DistinctBy(c => c.Key).OrderBy(c => c.Key, StringComparer.Ordinal).ToArray());
        Key = (scalar?.Key ?? "[" + rows + "x" + columns + ":" + string.Join(",", cells!.Select(c => c.Key)) + "]")
            + (Conditions.Count == 0 ? "" : "{" + string.Join(";", Conditions.Select(c => c.Key)) + "}");
    }
    public static MathValue From(Scalar value, IEnumerable<Condition>? conditions = null)
        => new(value ?? throw new ArgumentNullException(nameof(value)), null, 1, 1, conditions);
    public static MathValue FromMatrix(Scalar[,] entries, IEnumerable<Condition>? conditions = null)
    {
        ArgumentNullException.ThrowIfNull(entries);
        int rows = entries.GetLength(0), columns = entries.GetLength(1);
        if (rows == 0 || columns == 0) throw new ArgumentException("A matrix needs at least one row and one column.", nameof(entries));
        var flat = new Scalar[rows * columns];
        for (int r = 0; r < rows; r++) for (int c = 0; c < columns; c++) flat[r * columns + c] = entries[r, c] ?? throw new ArgumentNullException(nameof(entries));
        return new(null, flat, rows, columns, conditions);
    }
    internal static MathValue Matrix(int rows, int columns, Scalar[] flat) => new(null, flat, rows, columns, null);
    public Scalar Scalar => scalar ?? throw new MathDomainException(MathErrorCode.MatrixNotSupported, "This operation is not defined for matrices.");
    public Scalar this[int row, int column] => cells is null ? row == 0 && column == 0 ? scalar! : throw new ArgumentOutOfRangeException(nameof(row))
        : (uint)row < Rows && (uint)column < Columns ? cells[row * Columns + column] : throw new ArgumentOutOfRangeException(nameof(row));
    internal IReadOnlyList<Scalar> Entries => cells ?? [scalar!];
    public IReadOnlyList<string> FreeSymbols => Array.AsReadOnly(Entries.SelectMany(e => e.FreeSymbols)
        .Concat(Conditions.SelectMany(c => c.Scalars).SelectMany(s => s.FreeSymbols)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
    /// <summary>The value itself has no free symbols; its conditions may still mention some.</summary>
    public bool IsConstant => Entries.All(e => e.IsConstant);
    public MathValue WithConditions(IEnumerable<Condition> conditions) => new(scalar, cells, Rows, Columns, Conditions.Concat(conditions));
    public MathValue WithoutConditions() => Conditions.Count == 0 ? this : new(scalar, cells, Rows, Columns, null);
    public bool Equals(MathValue? other) => other is not null && Key == other.Key;
    public override bool Equals(object? obj) => obj is MathValue other && Equals(other);
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Key);
    public override string ToString() => Key;
}
