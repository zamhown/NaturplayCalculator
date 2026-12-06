namespace NaturplayMath.Exceptions;

public sealed class MathDomainException : MathException
{
    public MathDomainException(string message) : base(MathErrorCode.Undefined, message) { }
    public MathDomainException(MathErrorCode code, string message) : base(code, message) { }
}
