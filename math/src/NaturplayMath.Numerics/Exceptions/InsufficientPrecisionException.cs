namespace NaturplayMath.Exceptions;

public sealed class InsufficientPrecisionException : MathException
{
    public InsufficientPrecisionException(string message) : base(MathErrorCode.InsufficientPrecision, message) { }
}
