using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;
using NaturplayCalculator.Presentation.Layout;
using SkiaSharp;
using System.Diagnostics;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>Draws the shared TeX layout directly into Uno's GPU canvas.</summary>
public sealed class FormulaView : SKCanvasElement
{
    private static readonly MathFontMetrics Metrics = new();
    private TexCaretStop? caret;
    private SKColor color, caretColor, slotColor, inactiveColor;
    private TexSpan? activeScope;
    private IReadOnlyList<TexRect> selection = Array.Empty<TexRect>();
    private SKColor selectionColor;
    private FormulaFrame? frame;
    private FormulaTransition? transition;
    private long transitionStarted;
    private double drawingLeft, drawingTop;
    private bool hasPlaceholder;
    private (double Scale, double X, double Y)? renderedGrid;
    private readonly DispatcherTimer animationTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    public TexRenderResult? Layout { get; private set; }
    public string Latex { get; private set; } = "";
    // Static key faces need only their visible strokes, without the editor's
    // caret extents and canvas margin reducing the glyph inside a small key.
    public bool FitToInk { get; init; }
    /// <summary>A single run of text on one baseline, such as an operator name.</summary>
    public bool IsWord => Layout != null && IsWordLayout(Layout);
    public event Action<TexCaretStop>? CaretTapped;
    private static readonly Dictionary<string, (double Width, double Height, bool IsWord)> UnitInk = new();

    public FormulaView()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        animationTimer.Tick += (_, _) =>
        {
            if (Progress >= 1) { transition = null; animationTimer.Stop(); SetCanvasBounds(null); }
            Invalidate();
        };
        Loaded += (_, _) =>
        {
            if (transition == null) return;
            if (Progress < 1) animationTimer.Start();
            else { transition = null; SetCanvasBounds(null); Invalidate(); }
        };
        Unloaded += (_, _) => animationTimer.Stop();
        // A placeholder frame is aligned to device pixels when drawn; redraw it
        // when the face lands on a different sub-pixel position or scale.
        LayoutUpdated += (_, _) =>
        {
            if (hasPlaceholder && DeviceGrid() is { } grid && (renderedGrid is not { } drawn || Math.Abs(grid.Scale - drawn.Scale) > 1e-3
                || Phase(grid.X) != Phase(drawn.X) || Phase(grid.Y) != Phase(drawn.Y))) Invalidate();
        };
        Tapped += (_, e) =>
        {
            if (Layout == null) return;
            var p = e.GetPosition(this);
            CaretTapped?.Invoke(HitTest(p.X, p.Y));
            e.Handled = true;
        };
    }

    public void SetFormula(string latex, double size, Windows.UI.Color foreground, Windows.UI.Color insertion, Windows.UI.Color emptySlot,
        FormulaView? transitionFrom = null, bool animate = false, bool preserveVerticalCenter = false)
    {
        // Snapshot an interrupted animation before replacing its layout. Fast
        // input therefore continues from the visible frame, not an old endpoint.
        var previous = transitionFrom?.CurrentFrame() ?? CurrentFrame();
        animationTimer.Stop(); transition = null;
        Latex = latex;
        Layout = new TexLayoutEngine(Metrics).Render(latex, size);
        frame = FormulaFrame.FromLayout(Layout);
        // Static key faces draw placeholder frames and fraction bars on whole pixels.
        hasPlaceholder = FitToInk && Layout.Commands.Any(command => command.Kind == TexDrawKind.Rule || command.Kind == TexDrawKind.Polyline && command.Text == "□");
        if (animate && !MacMotionPreferences.ReduceMotion)
        {
            previous ??= new FormulaFrame(frame.Width, frame.Height, Array.Empty<FormulaDrawing>());
            var next = new FormulaTransition(previous, frame, preserveVerticalCenter);
            if (next.CanAnimate) { transition = next; transitionStarted = Stopwatch.GetTimestamp(); }
        }
        color = NativeColor(foreground); caretColor = NativeColor(insertion); slotColor = NativeColor(emptySlot);
        SetCanvasBounds(transition?.At(0));
        AutomationProperties.SetName(this, latex);
        if (transition != null && IsLoaded) animationTimer.Start();
        Invalidate();
    }

    private double Progress => Stopwatch.GetElapsedTime(transitionStarted).TotalMilliseconds / FormulaTransition.DurationMilliseconds;
    private FormulaFrame? CurrentFrame() => transition?.At(Progress) ?? frame;

    public TexCaretStop HitTest(double x, double y) => Layout!.HitTest(x - 3 - drawingLeft, y - 3 - drawingTop);
    public Rect CaretBounds(TexCaretStop value) => new(value.X + 3 + drawingLeft,
        value.Top + 3 + drawingTop, 2, value.Height);

    private void SetCanvasBounds(FormulaFrame? outgoing)
    {
        if (Layout == null) return;
        if (FitToInk && Layout.Commands.Count > 0)
        {
            var (inkLeft, inkTop, inkRight, inkBottom) = InkBox(Layout);
            // One point of bleed preserves antialiasing at the outer strokes.
            drawingLeft = -inkLeft - 2; drawingTop = -inkTop - 2;
            Width = Math.Ceiling(inkRight - inkLeft) + 2;
            Height = Math.Ceiling(inkBottom - inkTop) + 2;
            Margin = new Thickness(0);
            return;
        }
        double left = 0, top = 0, right = Layout.Width, bottom = Layout.Height;
        if (outgoing != null)
            foreach (var drawing in outgoing.Drawing.Where(d => d.Opacity > .001))
            {
                if (drawing.Kind is TexDrawKind.Polyline or TexDrawKind.CubicCurve)
                {
                    foreach (var point in drawing.Points)
                    {
                        left = Math.Min(left, point.X - drawing.Thickness);
                        right = Math.Max(right, point.X + drawing.Thickness);
                        top = Math.Min(top, point.Y - drawing.Thickness);
                        bottom = Math.Max(bottom, point.Y + drawing.Thickness);
                    }
                }
                else
                {
                    left = Math.Min(left, drawing.Bounds.X); right = Math.Max(right, drawing.Bounds.Right);
                    top = Math.Min(top, drawing.Bounds.Y); bottom = Math.Max(bottom, drawing.Bounds.Bottom);
                }
            }
        drawingLeft = Math.Ceiling(-left); drawingTop = Math.Ceiling(-top);
        double extraRight = Math.Ceiling(right - Layout.Width), extraBottom = Math.Ceiling(bottom - Layout.Height);
        Width = Math.Ceiling(Layout.Width) + 8 + drawingLeft + extraRight;
        Height = Math.Ceiling(Layout.Height) + 8 + drawingTop + extraBottom;
        // Give the GPU surface room for outgoing strokes without changing its
        // final layout footprint. Remove this bleed when the tween finishes.
        Margin = new Thickness(-drawingLeft, -drawingTop, -extraRight, -extraBottom);
    }

    /// <summary>Extent of a fitted face at a size, without its antialiasing bleed.
    /// Fitted glyph runs scale linearly, so each formula is laid out only once.</summary>
    public static (double Width, double Height, bool IsWord) MeasureInk(string latex, double size)
    {
        if (!UnitInk.TryGetValue(latex, out var unit))
        {
            var layout = new TexLayoutEngine(Metrics).Render(latex, 100);
            var (left, top, right, bottom) = layout.Commands.Count > 0 ? InkBox(layout) : default;
            UnitInk[latex] = unit = ((right - left) / 100, (bottom - top) / 100, IsWordLayout(layout));
        }
        return (unit.Width * size, unit.Height * size, unit.IsWord);
    }

    // An outlined operand placeholder stands on the baseline like a character.
    private static bool IsWordLayout(TexRenderResult layout) => layout.Commands.Count > 0 && !layout.Regions.Any(region => region.IsEmptySlot)
        && layout.Commands.All(command => (command.Kind == TexDrawKind.Glyph || command.Text == "□")
            && Math.Abs(command.Baseline - layout.Commands[0].Baseline) < .01 && Math.Abs(command.FontSize - layout.Commands[0].FontSize) < .01);

    private static (double Left, double Top, double Right, double Bottom) InkBox(TexRenderResult layout)
    {
        var ink = layout.Commands.Select(command =>
        {
            if (command.Points.Count == 0) return command.Bounds;
            double left = command.Points.Min(p => p.X) - command.Thickness / 2;
            double top = command.Points.Min(p => p.Y) - command.Thickness / 2;
            return new TexRect(left, top,
                command.Points.Max(p => p.X) + command.Thickness / 2 - left,
                command.Points.Max(p => p.Y) + command.Thickness / 2 - top);
        }).ToArray();
        double inkTop = ink.Min(r => r.Y), inkBottom = ink.Max(r => r.Bottom);
        if (IsWordLayout(layout))
        {
            // A word spans one typographic band, from above the ascenders to below
            // the descenders, rather than its own strokes: cos and log then keep
            // the baseline of sin and ln wherever their faces are centred.
            var first = layout.Commands[0];
            inkTop = Math.Min(inkTop, first.Baseline - .85 * first.FontSize);
            inkBottom = Math.Max(inkBottom, first.Baseline + .35 * first.FontSize);
        }
        return (ink.Min(r => r.X), inkTop, ink.Max(r => r.Right), inkBottom);
    }

    public void ShowCaret(TexCaretStop? value) { caret = value; Invalidate(); }
    public void ShowSelection(IReadOnlyList<TexRect> bounds, Windows.UI.Color background)
    { selection = bounds; selectionColor = NativeColor(background); Invalidate(); }
    public void ShowScope(TexSpan? scope, Windows.UI.Color inactive)
    { activeScope = scope; inactiveColor = NativeColor(inactive); Invalidate(); }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (Layout == null || CurrentFrame() is not { } visible) return;
        var grid = renderedGrid = hasPlaceholder ? DeviceGrid() : null;
        canvas.Save();
        canvas.Translate((float)(3 + drawingLeft), (float)(3 + drawingTop));
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        // Merge overlapping boxes in a path so translucent system selection
        // color does not become darker where glyphs and structural rules meet.
        using (var path = new SKPathBuilder())
        {
            foreach (var bounds in selection)
            {
                var rect = Rect(bounds); rect.Inflate(1.5f, 2);
                path.AddRect(rect);
            }
            paint.Color = selectionColor;
            using var highlight = path.Detach(); canvas.DrawPath(highlight, paint);
        }
        foreach (var command in visible.Drawing)
        {
            if (command.Opacity <= .001) continue;
            bool active = activeScope is not { } scope || command.Span.Start >= scope.Start && command.Span.End <= scope.End;
            bool placeholder = command.Kind == TexDrawKind.Polyline && command.Text == "□" && command.Points.Count > 0;
            var ink = command.IsSlot || placeholder ? slotColor : active ? color : inactiveColor;
            paint.Color = ink.WithAlpha((byte)Math.Clamp(Math.Round(ink.Alpha * command.Opacity), 0, 255));
            paint.Style = SKPaintStyle.Fill;
            if (command.IsSlot) canvas.DrawRoundRect(Rect(command.Bounds), 2, 2, paint);
            else if (placeholder) DrawPlaceholder(canvas, command, paint, grid);
            else if (command.Kind == TexDrawKind.Glyph)
            {
                using var font = Metrics.CreateFont(command.FontSize, command.Font);
                canvas.DrawText(command.Text, (float)command.OriginX, (float)command.Baseline, SKTextAlign.Left, font, paint);
            }
            else if (command.Kind == TexDrawKind.Rule) canvas.DrawRect(grid is { } g ? AlignedBar(command.Bounds, g) : Rect(command.Bounds), paint);
            else
            {
                if (command.Points.Count < 2) continue;
                using var path = new SKPathBuilder();
                path.MoveTo((float)command.Points[0].X, (float)command.Points[0].Y);
                if (command.Kind == TexDrawKind.CubicCurve)
                {
                    for (int i = 1; i + 2 < command.Points.Count; i += 3)
                        path.CubicTo(Point(command.Points[i]), Point(command.Points[i + 1]), Point(command.Points[i + 2]));
                }
                else foreach (var point in command.Points.Skip(1)) path.LineTo(Point(point));
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = (float)command.Thickness;
                paint.StrokeCap = SKStrokeCap.Square;
                using var built = path.Detach();
                canvas.DrawPath(built, paint);
            }
        }
        if (caret != null)
        {
            using var pen = new SKPaint { Color = caretColor, StrokeWidth = 1.6f, IsAntialias = true };
            canvas.DrawLine((float)caret.X, (float)caret.Top, (float)caret.X, (float)(caret.Top + caret.Height), pen);
        }
        canvas.Restore();
    }

    // An operand placeholder is a frame of four filled bars on whole device
    // pixels, a step lighter than the glyphs around it.
    private void DrawPlaceholder(SKCanvas canvas, FormulaDrawing drawing, SKPaint paint, (double Scale, double X, double Y)? grid)
    {
        double half = drawing.Thickness / 2, offsetX = 3 + drawingLeft, offsetY = 3 + drawingTop;
        var aligned = grid is { } g
            ? PixelFrame.Align(drawing.Points.Min(p => p.X) - half + offsetX, drawing.Points.Min(p => p.Y) - half + offsetY,
                drawing.Points.Max(p => p.X) + half + offsetX, drawing.Points.Max(p => p.Y) + half + offsetY, drawing.Thickness, g.Scale, g.X, g.Y)
            : new PixelFrame(drawing.Points.Min(p => p.X) - half + offsetX, drawing.Points.Min(p => p.Y) - half + offsetY,
                drawing.Points.Max(p => p.X) + half + offsetX, drawing.Points.Max(p => p.Y) + half + offsetY, drawing.Thickness);
        float left = (float)(aligned.Left - offsetX), top = (float)(aligned.Top - offsetY);
        float width = (float)(aligned.Right - aligned.Left), height = (float)(aligned.Bottom - aligned.Top), line = (float)aligned.Stroke;
        canvas.DrawRect(SKRect.Create(left, top, width, line), paint);
        canvas.DrawRect(SKRect.Create(left, top + height - line, width, line), paint);
        canvas.DrawRect(SKRect.Create(left, top + line, line, height - 2 * line), paint);
        canvas.DrawRect(SKRect.Create(left + width - line, top + line, line, height - 2 * line), paint);
    }

    private SKRect AlignedBar(TexRect bounds, (double Scale, double X, double Y) grid)
    {
        double offsetX = 3 + drawingLeft, offsetY = 3 + drawingTop;
        var bar = PixelFrame.Bar(bounds.X + offsetX, bounds.Y + offsetY, bounds.Right + offsetX, bounds.Bottom + offsetY, grid.Scale, grid.X, grid.Y);
        return new SKRect((float)(bar.Left - offsetX), (float)(bar.Top - offsetY), (float)(bar.Right - offsetX), (float)(bar.Bottom - offsetY));
    }

    // Device pixels per local unit, and where the local origin falls in device pixels.
    private (double Scale, double X, double Y)? DeviceGrid()
    {
        if (XamlRoot is not { Content: UIElement root } xamlRoot || !IsLoaded) return null;
        try
        {
            var transform = TransformToVisual(root);
            var origin = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
            var unit = transform.TransformPoint(new Windows.Foundation.Point(1, 0));
            double scale = (unit.X - origin.X) * xamlRoot.RasterizationScale;
            return scale > 0 ? (scale, origin.X * xamlRoot.RasterizationScale, origin.Y * xamlRoot.RasterizationScale) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    private static double Phase(double device) => Math.Round(device - Math.Floor(device), 2);

    private static SKColor NativeColor(Windows.UI.Color value) => new(value.R, value.G, value.B, value.A);
    private static SKRect Rect(TexRect r) => new((float)r.X, (float)r.Y, (float)r.Right, (float)r.Bottom);
    private static SKPoint Point(TexPoint p) => new((float)p.X, (float)p.Y);

    private sealed class MathFontMetrics : ITexFontMetrics
    {
        private readonly SKTypeface regular = SKTypeface.FromFamilyName("STIX Two Math");
        private readonly SKTypeface italic = SKTypeface.FromFamilyName("STIX Two Text", SKFontStyle.Italic);
        private readonly SKTypeface bold = SKTypeface.FromFamilyName("STIX Two Text", SKFontStyle.Bold);
        public SKFont CreateFont(double size, TexFont font) => new(font == TexFont.MathItalic ? italic : font == TexFont.Bold ? bold : regular, (float)size)
        { Edging = SKFontEdging.SubpixelAntialias, Subpixel = true };

        public TexGlyphMetrics Measure(string text, double fontSize, TexFont font)
        {
            using var skFont = CreateFont(fontSize, font);
            float advance = skFont.MeasureText(text, out var ink);
            return new TexGlyphMetrics(Math.Max(0, advance), Math.Max(0, -ink.Top) + .5,
                Math.Max(0, ink.Bottom) + .5, ink.Left, ink.Right);
        }
    }
}
