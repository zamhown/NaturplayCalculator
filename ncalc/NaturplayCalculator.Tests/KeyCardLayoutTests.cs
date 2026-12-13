using System;
using System.Linq;
using NaturplayCalculator.Presentation.Layout;
using Xunit;

namespace NaturplayCalculator.Tests;

// The instrument groups its keys on a few rounded cards; 2nd, ƒ, DEL and AC stand
// outside them as controls. Both hosts draw the cards from this geometry.
public sealed class KeyCardLayoutTests
{
    private const double Tolerance = 1e-6;

    [Fact]
    public void EveryWindowSizeCarriesItsKeysOnSeparateCards()
    {
        int checkedLayouts = 0;
        for (double width = 300; width <= 3400; width = Math.Ceiling(width * 1.09))
            for (double height = 360; height <= 2400; height = Math.Ceiling(height * 1.09))
            {
                AssertCards(SurfaceLayout.Compute(width, height), $"{width}×{height}");
                AssertCards(SurfaceLayout.Compute(width, height, symbolic: true), $"{width}×{height} symbolic");
                checkedLayouts++;
            }
        Assert.True(checkedLayouts > 300);
    }

    [Theory]
    [InlineData(500, 780)]
    [InlineData(620, 780)]
    [InlineData(300, 360)]
    [InlineData(1100, 950)]
    public void PortraitSetsFunctionsNumbersAndOperatorsOnThreeCardsOfOneHeight(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        Assert.Equal(SurfacePosture.Portrait, layout.Posture);
        Assert.Equal(new[] { KeyTone.Function, KeyTone.Number, KeyTone.Operator }, layout.Cards.OrderBy(card => card.Bounds.X).Select(card => card.Tone));
        foreach (var card in layout.Cards)
        {
            Near(layout.Cards[0].Bounds.Y, card.Bounds.Y);
            Near(layout.Cards[0].Bounds.Height, card.Bounds.Height);
        }
        // The control row (2nd, ƒ, navigation, DEL, AC) runs above all three cards.
        double top = layout.Cards[0].Bounds.Y;
        Assert.True(layout.Navigation.Bottom <= top + Tolerance);
        foreach (var key in layout.Keys.Where(key => key.Group is KeyGroup.Modifier or KeyGroup.Clear))
            Assert.True(key.Bounds.Bottom <= top + Tolerance, key.Label);
        Assert.Equal(KeyTone.Operator, CardOf(layout, "=").Tone);
        Assert.Equal(KeyTone.Operator, CardOf(layout, "(").Tone);
    }

    [Theory]
    [InlineData(1000, 620)]
    [InlineData(1728, 1021)]
    [InlineData(480, 360)]
    public void LandscapeSetsFunctionAndNumberCardsBesideTheirOperatorCards(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        Assert.Equal(SurfacePosture.Landscape, layout.Posture);
        Assert.Equal(4, layout.Cards.Count);
        var function = Assert.Single(layout.Cards, card => card.Tone == KeyTone.Function);
        var number = Assert.Single(layout.Cards, card => card.Tone == KeyTone.Number);
        var operators = layout.Cards.Where(card => card.Tone == KeyTone.Operator).OrderBy(card => card.Bounds.Y).ToArray();
        Assert.Equal(2, operators.Length);
        Near(function.Bounds.X, number.Bounds.X);
        Assert.True(number.Bounds.Y >= function.Bounds.Bottom + SurfaceLayout.ZoneGap - Tolerance);
        // Templates and brackets sit beside the functions; the arithmetic keys and equals beside the numbers.
        Near(function.Bounds.Y, operators[0].Bounds.Y);
        Near(function.Bounds.Height, operators[0].Bounds.Height);
        Near(number.Bounds.Bottom, operators[1].Bounds.Bottom);
        Assert.Equal(operators[0], CardOf(layout, "("));
        Assert.Equal(operators[1], CardOf(layout, "="));
        // DEL and AC stand directly above the arithmetic card, level with the constants.
        var clear = layout.Keys.Single(key => key.Label == "DEL");
        Near(number.Bounds.Y, clear.Bounds.Y);
        Near(operators[1].Bounds.Y, clear.Bounds.Bottom);
    }

    [Theory]
    [InlineData(360, 800)]
    [InlineData(300, 640)]
    public void SlimStacksTheFunctionCardOverTheNumberCard(double width, double height)
    {
        var layout = SurfaceLayout.Compute(width, height);
        Assert.Equal(SurfacePosture.Slim, layout.Posture);
        Assert.Equal(new[] { KeyTone.Function, KeyTone.Number }, layout.Cards.OrderBy(card => card.Bounds.Y).Select(card => card.Tone));
        Near(layout.Cards[0].Bounds.X, layout.Cards[1].Bounds.X);
        Near(layout.Cards[0].Bounds.Width, layout.Cards[1].Bounds.Width);
        // The phone pad keeps its operator column and equals on the number card.
        foreach (string label in new[] { "÷", "×", "−", "+", "=" }) Assert.Equal(KeyTone.Number, CardOf(layout, label).Tone);
        foreach (string label in new[] { "(", ")", "group", "fraction" }) Assert.Equal(KeyTone.Function, CardOf(layout, label).Tone);
    }

    private static void AssertCards(SurfaceLayout layout, string size)
    {
        size += $" ({layout.Posture})";
        var surface = new LayoutRect(0, 0, layout.Width, layout.Height);
        Assert.Equal(layout.Posture switch { SurfacePosture.Portrait => 3, SurfacePosture.Landscape => 4, _ => 2 }, layout.Cards.Count);
        for (int i = 0; i < layout.Cards.Count; i++)
        {
            var card = layout.Cards[i].Bounds;
            Assert.True(card.IsInside(surface), size);
            Assert.False(card.Overlaps(layout.Page), size);
            Assert.False(card.Overlaps(layout.Navigation), size);
            // A card is exactly as large as the keys it carries.
            var carried = layout.Keys.Where(key => key.Bounds.IsInside(card)).Select(key => key.Bounds).ToArray();
            Assert.NotEmpty(carried);
            Near(card.X, carried.Min(key => key.X)); Near(card.Y, carried.Min(key => key.Y));
            Near(card.Right, carried.Max(key => key.Right)); Near(card.Bottom, carried.Max(key => key.Bottom));
            Near(card.Width * card.Height, carried.Sum(key => key.Width * key.Height));
            // Neighbouring cards keep the zone gap between them.
            double half = SurfaceLayout.ZoneGap / 2 - Tolerance;
            var inflated = new LayoutRect(card.X - half, card.Y - half, card.Width + 2 * half, card.Height + 2 * half);
            for (int j = i + 1; j < layout.Cards.Count; j++)
            {
                var other = layout.Cards[j].Bounds;
                Assert.False(inflated.Overlaps(new LayoutRect(other.X - half, other.Y - half, other.Width + 2 * half, other.Height + 2 * half)), size);
            }
        }
        foreach (var key in layout.Keys)
        {
            var cards = layout.Cards.Where(card => key.Bounds.Overlaps(card.Bounds)).ToArray();
            if (key.Group is KeyGroup.Modifier or KeyGroup.Clear) { Assert.Empty(cards); continue; }
            var card = Assert.Single(cards);
            Assert.True(key.Bounds.IsInside(card.Bounds), $"{key.Label} at {size}");
            if (key.Group is KeyGroup.Digit or KeyGroup.Constant) Assert.Equal(KeyTone.Number, card.Tone);
            if (key.Group == KeyGroup.Function) Assert.Equal(KeyTone.Function, card.Tone);
        }
    }

    private static KeyCard CardOf(SurfaceLayout layout, string label)
    {
        var key = layout.Keys.Single(key => key.Label == label);
        return layout.Cards.Single(card => key.Bounds.IsInside(card.Bounds));
    }

    private static void Near(double expected, double actual) =>
        Assert.True(Math.Abs(expected - actual) <= Tolerance * Math.Max(1, Math.Abs(expected)), $"Expected {expected}, actual {actual}");
}
