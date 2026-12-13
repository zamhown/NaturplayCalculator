namespace NaturplayMath.Exceptions;

/// <summary>Stable failure categories. Hosts map codes to localized text; messages are diagnostics only.</summary>
public enum MathErrorCode
{
    InvalidSyntax, DivisionByZero, Undefined, IntegerRequired, CalculationLimit, UnboundVariable,
    MatrixNotSupported, RealRequired, MatrixNotSquare, MatrixDimensionMismatch, MatrixProductMismatch,
    SingularMatrix, MatrixDivision, DivisionByMatrix, InvalidMatrixExponent, InvalidStatisticsData,
    InsufficientPrecision, UnsupportedNotation
}

/// <summary>Base of every mathematical failure. The source span refers to the parsed input, when known.</summary>
public class MathException : ArithmeticException
{
    public MathErrorCode Code { get; }
    /// <summary>Optional payload, such as the name of an unbound variable.</summary>
    public string? Argument { get; }
    public int SourceStart { get; private set; } = -1;
    public int SourceLength { get; private set; }
    public MathException(MathErrorCode code, string message, string? argument = null) : base(message)
    {
        if (!Enum.IsDefined(code)) throw new ArgumentOutOfRangeException(nameof(code));
        Code = code; Argument = argument;
    }
    /// <summary>Records the innermost located span once; outer callers cannot overwrite it.</summary>
    public MathException AtSource(int start, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        if (SourceStart < 0 && start >= 0) { SourceStart = start; SourceLength = length; }
        return this;
    }
}
