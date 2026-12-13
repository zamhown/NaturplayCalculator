namespace NaturplayMath.Exceptions;

public sealed class CalculationBudgetExceededException : MathException
{
    public CalculationBudgetExceededException() : base(MathErrorCode.CalculationLimit, "The requested operation budget was exhausted.") { }
}
