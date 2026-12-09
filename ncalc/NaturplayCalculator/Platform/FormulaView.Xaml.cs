using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;
using Windows.Foundation;
using Windows.UI.Text;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>Draws the shared paint commands as XAML vector elements, so glyphs and
/// strokes stay sharp at every scale of the surface's Viewbox. The STIX Two faces
/// ship with the package: the macOS host draws the same faces from the system.</summary>
public sealed partial class FormulaView : Canvas
{
    private static readonly MathFontMetrics Metrics = new(labels: false), LabelMetrics = new(labels: true);
    private bool renderQueued;

    partial void InitializeCanvas()
    {
        // Glyph positions come from the layout and placeholder frames are aligned
        // to device pixels by the shared painter; layout rounding would move both.
        UseLayoutRounding = false;
    }

    /// <summary>Redraws once on the next UI turn, however often the state changes before it.</summary>
    public void Invalidate()
    {
        if (renderQueued) return;
        renderQueued = true;
        DispatcherQueue.TryEnqueue(Render);
    }

    private void Render()
    {
        renderQueued = false;
        Children.Clear();
        if (Scene() is not { } commands) return;
        double x = CanvasLeft, y = CanvasTop;
        foreach (var command in commands)
            if (Element(command, x, y, Faces) is { } element)
            {
                element.IsHitTestVisible = false;
                // Layout rounding would move each glyph, rule and block onto its own grid,
                // away from the positions the shared layout and pixel alignment computed.
                element.UseLayoutRounding = false;
                Children.Add(element);
            }
    }

    private static FrameworkElement? Element(PaintCommand command, double x, double y, MathFontMetrics faces)
    {
        var brush = new SolidColorBrush(Windows.UI.Color.FromArgb(command.Color.A, command.Color.R, command.Color.G, command.Color.B));
        switch (command.Kind)
        {
            case PaintKind.Region:
            {
                // One fill of the union: overlapping boxes do not darken a translucent color.
                var union = new GeometryGroup { FillRule = FillRule.Nonzero };
                foreach (var r in command.Rects) union.Children.Add(new RectangleGeometry { Rect = new Rect(r.X + x, r.Y + y, r.Width, r.Height) });
                return new Path { Data = union, Fill = brush };
            }
            case PaintKind.RoundedRect:
            case PaintKind.Rect:
            {
                var r = command.Rects[0];
                var shape = new Rectangle { Width = Math.Max(0, r.Width), Height = Math.Max(0, r.Height), Fill = brush, RadiusX = command.Radius, RadiusY = command.Radius };
                SetLeft(shape, r.X + x); SetTop(shape, r.Y + y);
                return shape;
            }
            case PaintKind.Glyph:
            {
                var glyph = command.Drawing!;
                var text = faces.Text(glyph.Text, glyph.FontSize, glyph.Font);
                text.Foreground = brush;
                // The TextBlock draws the whole glyph; only its origin moves so that
                // its real baseline lands on the layout baseline.
                text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                SetLeft(text, glyph.OriginX + x); SetTop(text, glyph.Baseline + y - text.BaselineOffset);
                return text;
            }
            case PaintKind.Stroke:
            {
                var stroke = command.Drawing!;
                var figure = new PathFigure { StartPoint = Point(stroke.Points[0], x, y), IsClosed = false, IsFilled = false };
                if (stroke.Kind == TexDrawKind.CubicCurve)
                {
                    for (int i = 1; i + 2 < stroke.Points.Count; i += 3)
                        figure.Segments.Add(new BezierSegment
                        {
                            Point1 = Point(stroke.Points[i], x, y), Point2 = Point(stroke.Points[i + 1], x, y), Point3 = Point(stroke.Points[i + 2], x, y)
                        });
                }
                else foreach (var point in stroke.Points.Skip(1)) figure.Segments.Add(new LineSegment { Point = Point(point, x, y) });
                var geometry = new PathGeometry();
                geometry.Figures.Add(figure);
                return new Path
                {
                    Data = geometry, Stroke = brush, StrokeThickness = command.Thickness,
                    StrokeStartLineCap = command.Round ? PenLineCap.Round : PenLineCap.Square, StrokeEndLineCap = command.Round ? PenLineCap.Round : PenLineCap.Square,
                    StrokeLineJoin = command.Round ? PenLineJoin.Round : PenLineJoin.Miter
                };
            }
            case PaintKind.Line:
                return new Line
                {
                    X1 = command.From.X + x, Y1 = command.From.Y + y, X2 = command.To.X + x, Y2 = command.To.Y + y,
                    Stroke = brush, StrokeThickness = command.Thickness
                };
            default:
                return null;
        }
    }

    private static Point Point(TexPoint p, double x, double y) => new(p.X + x, p.Y + y);

    /// <summary>DirectWrite metrics of the packaged STIX Two faces; TextBlock draws them with the same shaping.</summary>
    private sealed class MathFontMetrics(bool labels) : ITexFontMetrics
    {
        private const string Fonts = "ms-appx:///Assets/Fonts/";
        private static readonly FontFamily Regular = new(Fonts + "STIXTwoMath-Regular.otf#STIX Two Math");
        private static readonly FontFamily Italic = new(Fonts + "STIXTwoText-Italic.otf#STIX Two Text");
        private static readonly FontFamily Bold = new(Fonts + "STIXTwoText-Bold.otf#STIX Two Text");
        private readonly Dictionary<(string, double, TexFont), TexGlyphMetrics> cache = new();

        // A key face writes plain words in the interface font; see FormulaInk.IsLabelText.
        private static readonly FontFamily Label = new(NativeWindow.InterfaceFont);
        private FontFamily Family(string text, TexFont font) => labels && font == TexFont.Roman && FormulaInk.IsLabelText(text) ? Label
            : font == TexFont.MathItalic ? Italic : font == TexFont.Bold ? Bold : Regular;
        private static FontStyle Style(TexFont font) => font == TexFont.MathItalic ? FontStyle.Italic : FontStyle.Normal;
        private static FontWeight Weight(TexFont font) => font == TexFont.Bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;

        public TextBlock Text(string text, double size, TexFont font) => new()
        {
            Text = text, FontFamily = Family(text, font), FontSize = size, FontStyle = Style(font), FontWeight = Weight(font),
            TextWrapping = TextWrapping.NoWrap, IsTextScaleFactorEnabled = false
        };

        public TexGlyphMetrics Measure(string text, double fontSize, TexFont font)
        {
            if (cache.TryGetValue((text, fontSize, font), out var metrics)) return metrics;
            using (var format = new CanvasTextFormat
            {
                FontFamily = Family(text, font).Source, FontSize = (float)fontSize, FontStyle = Style(font), FontWeight = Weight(font),
                // A known measurement baseline; ink extents relative to it do not depend on line spacing.
                LineSpacingMode = CanvasLineSpacingMode.Uniform, LineSpacing = (float)fontSize * 2, LineSpacingBaseline = (float)fontSize,
                WordWrapping = CanvasWordWrapping.NoWrap
            })
            using (var layout = new CanvasTextLayout(CanvasDevice.GetSharedDevice(), text, format, 0, 0))
            {
                // Math boxes use ink extents, not the font's line box. Half a DIP protects edge antialiasing.
                var ink = layout.DrawBounds;
                metrics = new TexGlyphMetrics(Math.Max(0, layout.LayoutBounds.Width), Math.Max(0, fontSize - ink.Y) + .5,
                    Math.Max(0, ink.Bottom - fontSize) + .5, ink.X, Math.Max(ink.X, ink.Right));
            }
            if (cache.Count >= 4096) cache.Clear();
            cache[(text, fontSize, font)] = metrics;
            return metrics;
        }
    }
}
