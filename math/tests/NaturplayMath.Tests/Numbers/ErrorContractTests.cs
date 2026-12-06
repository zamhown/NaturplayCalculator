using System.Threading;
using System;
using NaturplayMath.Numbers;
using Xunit;

namespace NaturplayMath.Tests.Numbers;

/// <summary>Callers localize and highlight errors from stable codes and source spans, never from message text.</summary>
public class ErrorContractTests
{
    [Fact]
    public void ExactDivisionByZeroIsACodedMathError()
    {
        foreach (var action in new Action[]
        {
            () => _ = new Rational(0, 0),
            () => _ = new Rational(1) / Rational.Zero,
            () => _ = new Rational(1) % Rational.Zero,
            () => _ = Rational.Zero.Reciprocal(),
            () => _ = new RealInterval(new(-1), new(1)).Reciprocal()
        })
        {
            var error = Assert.Throws<MathDomainException>(action);
            Assert.Equal(MathErrorCode.DivisionByZero, error.Code);
            Assert.IsAssignableFrom<MathException>(error);
        }
    }

    [Fact]
    public void EveryLibraryFailureCarriesItsCode()
    {
        Assert.Equal(MathErrorCode.Undefined, new MathDomainException("outside the domain").Code);
        Assert.Equal(MathErrorCode.IntegerRequired, new MathDomainException(MathErrorCode.IntegerRequired, "integer").Code);
        Assert.Equal(MathErrorCode.CalculationLimit, new CalculationBudgetExceededException().Code);
        Assert.Equal(MathErrorCode.InsufficientPrecision, new InsufficientPrecisionException("bound").Code);
        var unbound = new UnboundSymbolException("x");
        Assert.Equal(MathErrorCode.UnboundVariable, unbound.Code);
        Assert.Equal("x", unbound.Argument);
        Assert.Contains("x", unbound.Message);
        Assert.Throws<CalculationBudgetExceededException>(() => Rational.One.Pow(3, new ComputationContext(maxOperations: 1)));
    }

    [Fact]
    public void TheInnermostSourceSpanIsKept()
    {
        var error = new MathException(MathErrorCode.InvalidSyntax, "bad");
        Assert.Equal((-1, 0), (error.SourceStart, error.SourceLength));
        Assert.Same(error, error.AtSource(4, 2));
        Assert.Same(error, error.AtSource(0, 9));
        Assert.Equal((4, 2), (error.SourceStart, error.SourceLength));
        var unlocated = new MathException(MathErrorCode.Undefined, "x").AtSource(-1, 3).AtSource(1, 1);
        Assert.Equal((1, 1), (unlocated.SourceStart, unlocated.SourceLength));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathException(MathErrorCode.Undefined, "x").AtSource(0, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MathException((MathErrorCode)999, "x"));
    }
}

public class ResourcePolicyTests
{
    [Fact]
    public void ExactSizeAndTermLimitsArePartOfTheOperationPolicy()
    {
        var context = new ComputationContext(exactBitLimit: 128, termLimit: 8);
        Assert.Equal((128, 8), (context.ExactBitLimit, context.TermLimit));
        Assert.Equal((1 << 16, 1024), (ComputationContext.Default.ExactBitLimit, ComputationContext.Default.TermLimit));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ComputationContext(exactBitLimit: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ComputationContext(termLimit: 0));
        using var source = new CancellationTokenSource();
        var linked = context.WithCancellation(source.Token);
        Assert.Equal((128, 8, source.Token), (linked.ExactBitLimit, linked.TermLimit, linked.CancellationToken));
    }
}
