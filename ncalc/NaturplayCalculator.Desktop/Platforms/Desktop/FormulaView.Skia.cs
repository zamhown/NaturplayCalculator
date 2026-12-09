using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>Draws the shared paint commands directly into Uno's GPU canvas.</summary>
public sealed partial class FormulaView : SKCanvasElement
{
    private static readonly MathFontMetrics Metrics = new(labels: false), LabelMetrics = new(labels: true);

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Scene() is not { } commands) return;
        canvas.Save();
        canvas.Translate((float)CanvasLeft, (float)CanvasTop);
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var command in commands)
        {
            paint.Color = new SKColor(command.Color.R, command.Color.G, command.Color.B, command.Color.A);
            paint.Style = SKPaintStyle.Fill;
            switch (command.Kind)
            {
                case PaintKind.Region:
                {
                    using var path = new SKPathBuilder();
                    foreach (var bounds in command.Rects) path.AddRect(Rect(bounds));
                    using var region = path.Detach();
                    canvas.DrawPath(region, paint);
                    break;
                }
                case PaintKind.RoundedRect:
                    canvas.DrawRoundRect(Rect(command.Rects[0]), (float)command.Radius, (float)command.Radius, paint);
                    break;
                case PaintKind.Rect:
                    canvas.DrawRect(Rect(command.Rects[0]), paint);
                    break;
                case PaintKind.Glyph:
                {
                    var glyph = command.Drawing!;
                    using var font = Faces.CreateFont(glyph.FontSize, glyph.Font, glyph.Text);
                    canvas.DrawText(glyph.Text, (float)glyph.OriginX, (float)glyph.Baseline, SKTextAlign.Left, font, paint);
                    break;
                }
                case PaintKind.Stroke:
                {
                    var stroke = command.Drawing!;
                    using var path = new SKPathBuilder();
                    path.MoveTo((float)stroke.Points[0].X, (float)stroke.Points[0].Y);
                    if (stroke.Kind == TexDrawKind.CubicCurve)
                    {
                        for (int i = 1; i + 2 < stroke.Points.Count; i += 3)
                            path.CubicTo(Point(stroke.Points[i]), Point(stroke.Points[i + 1]), Point(stroke.Points[i + 2]));
                    }
                    else foreach (var point in stroke.Points.Skip(1)) path.LineTo(Point(point));
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = (float)command.Thickness;
                    paint.StrokeCap = command.Round ? SKStrokeCap.Round : SKStrokeCap.Square;
                    paint.StrokeJoin = command.Round ? SKStrokeJoin.Round : SKStrokeJoin.Miter;
                    using var built = path.Detach();
                    canvas.DrawPath(built, paint);
                    break;
                }
                case PaintKind.Line:
                {
                    using var pen = new SKPaint { Color = paint.Color, StrokeWidth = (float)command.Thickness, IsAntialias = true };
                    canvas.DrawLine((float)command.From.X, (float)command.From.Y, (float)command.To.X, (float)command.To.Y, pen);
                    break;
                }
            }
        }
        canvas.Restore();
    }

    private static SKRect Rect(TexRect r) => new((float)r.X, (float)r.Y, (float)r.Right, (float)r.Bottom);
    private static SKPoint Point(TexPoint p) => new((float)p.X, (float)p.Y);

    private sealed class MathFontMetrics(bool labels) : ITexFontMetrics
    {
        private readonly SKTypeface regular = SKTypeface.FromFamilyName("STIX Two Math");
        private readonly SKTypeface italic = SKTypeface.FromFamilyName("STIX Two Text", SKFontStyle.Italic);
        private readonly SKTypeface bold = SKTypeface.FromFamilyName("STIX Two Text", SKFontStyle.Bold);
        // A key face writes plain words in the interface font; see FormulaInk.IsLabelText.
        private readonly SKTypeface? label = labels ? SKTypeface.FromFamilyName(NativeWindow.InterfaceFont) : null;
        public SKFont CreateFont(double size, TexFont font, string text) => new(
            label != null && font == TexFont.Roman && FormulaInk.IsLabelText(text) ? label
            : font == TexFont.MathItalic ? italic : font == TexFont.Bold ? bold : regular, (float)size)
        { Edging = SKFontEdging.SubpixelAntialias, Subpixel = true };

        public TexGlyphMetrics Measure(string text, double fontSize, TexFont font)
        {
            using var skFont = CreateFont(fontSize, font, text);
            float advance = skFont.MeasureText(text, out var ink);
            return new TexGlyphMetrics(Math.Max(0, advance), Math.Max(0, -ink.Top) + .5,
                Math.Max(0, ink.Bottom) + .5, ink.Left, ink.Right);
        }
    }
}
