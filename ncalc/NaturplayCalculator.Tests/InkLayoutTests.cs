using System.Linq;
using Naturplay.Tex;
using Xunit;

namespace NaturplayCalculator.Tests
{
    public class InkLayoutTests
    {
        private sealed class InkMetrics : ITexFontMetrics
        {
            public TexGlyphMetrics Measure(string text, double size, TexFont font) =>
                new TexGlyphMetrics(text.Length * .55 * size, .65 * size, text.Contains("g") ? .22 * size : 0);
        }
        private sealed class OvershootMetrics : ITexFontMetrics
        {
            public TexGlyphMetrics Measure(string text, double size, TexFont font) =>
                new TexGlyphMetrics(text.Length * .55 * size, .66 * size, .03 * size);
        }
        private sealed class ItalicOverhangMetrics : ITexFontMetrics
        {
            public TexGlyphMetrics Measure(string text, double size, TexFont font) => text == "g"
                ? new TexGlyphMetrics(10, 10, 4, -1, 13) : new TexGlyphMetrics(10, 10, 0, 1, 9);
        }
        [Theory]
        [InlineData("9g-2", 2)][InlineData("9g", 2)][InlineData("gg", 1)]
        public void CaretClearsItalicInkAndCoversTheRowsDescenders(string latex, int offset)
        {
            var layout = new TexLayoutEngine(new ItalicOverhangMetrics()).Render(latex, 24);
            var g = layout.Commands.First(c => c.Text == "g");
            var caret = layout.CaretAt(offset);
            Assert.True(caret.X - g.Bounds.Right >= 1);
            Assert.True(caret.Top <= g.Bounds.Y);
            Assert.True(caret.Top + caret.Height >= g.Bounds.Bottom);
            Assert.NotEqual(g.Bounds.X, g.OriginX);
            Assert.Contains("x=\"" + g.OriginX.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + "\"", TexSvgWriter.Write(layout));
        }
        [Theory]
        [InlineData("3")][InlineData(@"\frac{1}{3}")][InlineData(@"\sqrt{\frac{3g-2}{3}}")]
        public void MathBoundsDoNotAddAParagraphDescenderReserveBelowTheInk(string latex)
        {
            var layout = new TexLayoutEngine(new InkMetrics()).Render(latex, 24);
            double bottom = layout.Commands.Max(c => c.Points.Count == 0 ? c.Bounds.Bottom : c.Points.Max(p => p.Y) + c.Thickness / 2);
            Assert.InRange(layout.Height - bottom, -.001, .001);
        }
        [Fact]
        public void ActualDescendersRemainInsideTheLayout()
        {
            var layout = new TexLayoutEngine(new InkMetrics()).Render("3g-2", 24);
            var digit = layout.Commands.First(c => c.Text == "3"); var g = layout.Commands.First(c => c.Text == "g");
            Assert.Equal(digit.Baseline, g.Baseline);
            Assert.True(g.Bounds.Bottom > digit.Bounds.Bottom);
            Assert.Equal(g.Bounds.Bottom, layout.Height, 6);
        }
        [Fact]
        public void SquarePlaceholderIsACellTheSizeOfADigitCentredOnTheMathAxis()
        {
            var engine = new TexLayoutEngine(new InkMetrics());
            var number = engine.Render("0", 24);
            var digit = number.Commands.Single();
            var layout = engine.Render(@"\square", 24);
            var box = layout.Commands.Single(c => c.Text == "□");
            // A closed stroke, not the font's wide em-square glyph.
            Assert.Equal(TexDrawKind.Polyline, box.Kind);
            Assert.Equal(5, box.Points.Count);
            Assert.Equal(box.Points[0].X, box.Points[4].X, 6); Assert.Equal(box.Points[0].Y, box.Points[4].Y, 6);
            // The cell has the size of the digit's ink box: narrower than tall.
            double left = box.Points.Min(p => p.X) - box.Thickness / 2, right = box.Points.Max(p => p.X) + box.Thickness / 2;
            double top = box.Points.Min(p => p.Y) - box.Thickness / 2, bottom = box.Points.Max(p => p.Y) + box.Thickness / 2;
            Assert.Equal(digit.Bounds.Width, right - left, 6);
            Assert.Equal(digit.Bounds.Height, bottom - top, 6);
            Assert.True(right - left < bottom - top);
            // It is centred on the math axis, like the fences and bars drawn around it,
            // and in its own advance: inside ( ) or | | it stands in the middle.
            Assert.Equal(box.Baseline - 24 * .25, (top + bottom) / 2, 6);
            Assert.Equal(layout.Width / 2, (left + right) / 2, 6);
        }
        [Fact]
        public void PlaceholderSuperscriptStandsClearOfItsBase()
        {
            var layout = new TexLayoutEngine(new InkMetrics()).Render(@"\square^{\square}", 24);
            var boxes = layout.Commands.Where(c => c.Text == "□").OrderBy(c => c.Points.Min(p => p.X)).ToArray();
            double baseRight = boxes[0].Points.Max(p => p.X) + boxes[0].Thickness / 2;
            double scriptLeft = boxes[1].Points.Min(p => p.X) - boxes[1].Thickness / 2;
            Assert.True(scriptLeft - baseRight >= 24 * .1 - 1e-6, $"gap {scriptLeft - baseRight}");
        }
        [Fact]
        public void PlaceholdersSitTheSameDistanceAboveAndBelowAFractionBar()
        {
            // Digits overshoot the baseline a little; the outlined box does not.
            var layout = new TexLayoutEngine(new OvershootMetrics()).Render(@"\frac{\square}{\square}", 24);
            var rule = layout.Commands.Single(c => c.Kind == TexDrawKind.Rule);
            var boxes = layout.Commands.Where(c => c.Text == "□").OrderBy(c => c.Points.Min(p => p.Y)).ToArray();
            double above = rule.Bounds.Y - (boxes[0].Points.Max(p => p.Y) + boxes[0].Thickness / 2);
            double below = boxes[1].Points.Min(p => p.Y) - boxes[1].Thickness / 2 - rule.Bounds.Bottom;
            Assert.Equal(above, below, 6);
        }
        [Fact]
        public void FractionClearanceIsMeasuredFromTheActualDescender()
        {
            var layout = new TexLayoutEngine(new InkMetrics()).Render(@"\frac{3g-2}{3}", 24);
            var g = layout.Commands.Single(c => c.Text == "g");
            var rule = layout.Commands.Single(c => c.Kind == TexDrawKind.Rule);
            var denominator = layout.Commands.Last(c => c.Text == "3");
            Assert.Equal(24 * .2, rule.Bounds.Y - g.Bounds.Bottom, 6);
            Assert.Equal(24 * .2, denominator.Bounds.Y - rule.Bounds.Bottom, 6);
        }
    }
}
