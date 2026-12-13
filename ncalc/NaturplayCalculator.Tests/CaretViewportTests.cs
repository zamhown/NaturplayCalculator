using NaturplayCalculator.Presentation.Input;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class CaretViewportTests
{
    [Theory]
    [InlineData(100, 200, 1000, 140, 32, 100)]
    [InlineData(100, 200, 1000, 400, 32, 248)]
    [InlineData(250, 200, 1000, 100, 32, 84)]
    [InlineData(100, 200, 1000, 0, 32, 0)]
    [InlineData(700, 200, 1000, 990, 10, 800)]
    [InlineData(80, 200, 120, 100, 20, 0)]
    [InlineData(0, 200, 1000, 300, 400, 284)]
    public void RevealsTheCaretWithMinimalMovementAndClampsToContent(
        double offset, double viewport, double extent, double caretStart, double caretLength, double expected)
    {
        double actual = CaretViewport.Reveal(offset, viewport, extent, caretStart, caretLength, 16);
        Assert.Equal(expected, actual, 6);
        Assert.Equal(actual, CaretViewport.Reveal(actual, viewport, extent, caretStart, caretLength, 16), 6);
    }

    [Fact]
    public void NestedFractionAndTallMatrixRowsCanBeRevealedOnEitherAxis()
    {
        double horizontal = CaretViewport.Reveal(0, 180, 900, 530, 2, 16);
        double vertical = CaretViewport.Reveal(0, 120, 750, 480, 34, 16);
        Assert.InRange(530 - horizontal, 16, 180 - 16 - 2);
        Assert.InRange(480 - vertical, 16, 120 - 16 - 34);
    }
}
