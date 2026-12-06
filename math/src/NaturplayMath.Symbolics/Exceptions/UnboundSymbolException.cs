namespace NaturplayMath.Exceptions;

public sealed class UnboundSymbolException : MathException
{
    public UnboundSymbolException(string name) : base(MathErrorCode.UnboundVariable, "No value was supplied for symbol " + name + ".", name) { }
}
