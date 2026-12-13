using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;
using System.Diagnostics;
using Windows.Foundation;

namespace NaturplayCalculator.Desktop.Controls;

/// <summary>Draws the shared TeX layout. Layout, motion, hit testing and every paint
/// decision live here; each host supplies only its canvas and font metrics
/// (Platforms/Desktop/FormulaView.Skia.cs on macOS, Platform/FormulaView.Xaml.cs on Windows).</summary>
public sealed partial class FormulaView
{
    private TexCaretStop? caret;
    private Windows.UI.Color color, caretColor, slotColor, inactiveColor;
    private TexSpan? activeScope;
    private IReadOnlyList<TexRect> selection = Array.Empty<TexRect>();
    private Windows.UI.Color selectionColor;
    private FormulaFrame? frame;
    private FormulaTransition? transition;
    private long transitionStarted;
    private double drawingLeft, drawingTop;
    private bool hasPlaceholder;
    private DeviceGrid? renderedGrid;
    private readonly DispatcherTimer animationTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    public TexRenderResult? Layout { get; private set; }
    public string Latex { get; private set; } = "";
    // Static key faces need only their visible strokes, without the editor's
    // caret extents and canvas margin reducing the glyph inside a small key.
    public bool FitToInk { get; init; }
    // A key face writes its words in the interface font, like the labels around it;
    // mathematical symbols and structures stay in the math font.
    public bool LabelFace { get; init; }
    private MathFontMetrics Faces => LabelFace ? LabelMetrics : Metrics;
    /// <summary>A single run of text on one baseline, such as an operator name.</summary>
    public bool IsWord => Layout != null && FormulaInk.IsWord(Layout);
    public event Action<TexCaretStop>? CaretTapped;
    private static readonly Dictionary<(string Latex, bool LabelFace), (double Width, double Height, bool IsWord)> UnitInk = new();

    public FormulaView()
    {
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        InitializeCanvas();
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
            if (hasPlaceholder && PixelGrid() is { } grid && (renderedGrid is not { } drawn || Math.Abs(grid.Scale - drawn.Scale) > 1e-3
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

    /// <summary>Optional host setup of the canvas, before any formula is set.</summary>
    partial void InitializeCanvas();

    public void SetFormula(string latex, double size, Windows.UI.Color foreground, Windows.UI.Color insertion, Windows.UI.Color emptySlot,
        FormulaView? transitionFrom = null, bool animate = false, bool preserveVerticalCenter = false, Func<FormulaFrame, FormulaTransition?>? morph = null,
        bool keepLine = false)
    {
        // Snapshot an interrupted animation before replacing its layout. Fast
        // input therefore continues from the visible frame, not an old endpoint.
        var previous = transitionFrom?.CurrentFrame() ?? CurrentFrame();
        double? line = keepLine ? Layout?.Baseline : null;
        animationTimer.Stop(); transition = null;
        Latex = latex;
        Layout = new TexLayoutEngine(Faces).Render(latex, size);
        if (line is { } before) previous = previous?.Transform(1, 0, Layout.Baseline - before);
        frame = FormulaFrame.FromLayout(Layout);
        // Static key faces draw placeholder frames and fraction bars on whole pixels.
        hasPlaceholder = FitToInk && Layout.Commands.Any(command => command.Kind == TexDrawKind.Rule || command.Kind == TexDrawKind.Polyline && command.Text == "□");
        // Strokes of the pen that turn into this formula.
        if (morph != null && !MotionPreferences.ReduceMotion && morph(frame) is { CanAnimate: true } written)
        { transition = written; transitionStarted = Stopwatch.GetTimestamp(); animate = false; }
        if (animate && !MotionPreferences.ReduceMotion)
        {
            previous ??= new FormulaFrame(frame.Width, frame.Height, Array.Empty<FormulaDrawing>());
            var next = new FormulaTransition(previous, frame, preserveVerticalCenter);
            if (next.CanAnimate) { transition = next; transitionStarted = Stopwatch.GetTimestamp(); }
        }
        color = foreground; caretColor = insertion; slotColor = emptySlot;
        SetCanvasBounds(transition?.At(0));
        AutomationProperties.SetName(this, latex);
        if (transition != null && IsLoaded) animationTimer.Start();
        Invalidate();
    }

    private double Progress => Stopwatch.GetElapsedTime(transitionStarted).TotalMilliseconds / (transition?.Duration ?? FormulaTransition.DurationMilliseconds);
    private FormulaFrame? CurrentFrame() => transition?.At(Progress) ?? frame;

    public TexCaretStop HitTest(double x, double y) => Layout!.HitTest(x - 3 - drawingLeft, y - 3 - drawingTop);
    public Rect CaretBounds(TexCaretStop value) => new(value.X + 3 + drawingLeft,
        value.Top + 3 + drawingTop, 2, value.Height);

    // Drawing coordinates start at this offset inside the canvas.
    private double CanvasLeft => 3 + drawingLeft;
    private double CanvasTop => 3 + drawingTop;

    private void SetCanvasBounds(FormulaFrame? outgoing)
    {
        if (Layout == null) return;
        if (FitToInk && Layout.Commands.Count > 0)
        {
            var (inkLeft, inkTop, inkRight, inkBottom) = FormulaInk.Box(Layout);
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
        // Give the canvas room for outgoing strokes without changing its
        // final layout footprint. Remove this bleed when the tween finishes.
        Margin = new Thickness(-drawingLeft, -drawingTop, -extraRight, -extraBottom);
    }

    /// <summary>Extent of a fitted face at a size, without its antialiasing bleed.
    /// Fitted glyph runs scale linearly, so each formula is laid out only once.</summary>
    public static (double Width, double Height, bool IsWord) MeasureInk(string latex, double size, bool labelFace = false)
    {
        if (!UnitInk.TryGetValue((latex, labelFace), out var unit))
        {
            var layout = new TexLayoutEngine(labelFace ? LabelMetrics : Metrics).Render(latex, 100);
            var (left, top, right, bottom) = layout.Commands.Count > 0 ? FormulaInk.Box(layout) : default;
            UnitInk[(latex, labelFace)] = unit = ((right - left) / 100, (bottom - top) / 100, FormulaInk.IsWord(layout));
        }
        return (unit.Width * size, unit.Height * size, unit.IsWord);
    }

    public void ShowCaret(TexCaretStop? value) { caret = value; Invalidate(); }
    public void ShowSelection(IReadOnlyList<TexRect> bounds, Windows.UI.Color background)
    { selection = bounds; selectionColor = background; Invalidate(); }
    public void ShowScope(TexSpan? scope, Windows.UI.Color inactive)
    { activeScope = scope; inactiveColor = inactive; Invalidate(); }

    /// <summary>What to draw now, in drawing coordinates (after <see cref="CanvasLeft"/>, <see cref="CanvasTop"/>).</summary>
    private IReadOnlyList<PaintCommand>? Scene()
    {
        if (Layout == null || CurrentFrame() is not { } visible) return null;
        var grid = renderedGrid = hasPlaceholder ? PixelGrid() : null;
        return FormulaPaint.Build(visible, new FormulaPalette(Ink(color), Ink(caretColor), Ink(slotColor), Ink(inactiveColor), Ink(selectionColor)),
            selection, activeScope, caret, grid, CanvasLeft, CanvasTop);
    }

    // Device pixels per local unit, and where the local origin falls in device pixels.
    private DeviceGrid? PixelGrid()
    {
        if (XamlRoot is not { Content: UIElement root } xamlRoot || !IsLoaded) return null;
        try
        {
            var transform = TransformToVisual(root);
            var origin = transform.TransformPoint(new Windows.Foundation.Point(0, 0));
            var unit = transform.TransformPoint(new Windows.Foundation.Point(1, 0));
            double scale = (unit.X - origin.X) * xamlRoot.RasterizationScale;
            return scale > 0 ? new DeviceGrid(scale, origin.X * xamlRoot.RasterizationScale, origin.Y * xamlRoot.RasterizationScale) : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return null; }
    }

    private static double Phase(double device) => Math.Round(device - Math.Floor(device), 2);
    private static PaintColor Ink(Windows.UI.Color value) => new(value.A, value.R, value.G, value.B);
}
