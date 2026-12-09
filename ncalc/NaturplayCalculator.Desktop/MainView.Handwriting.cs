using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Animation;
using NaturplayCalculator.Presentation.Handwriting;
using NaturplayCalculator.Presentation.Layout;

namespace NaturplayCalculator.Desktop;

// Handwriting. In this mode the paper is a sheet to write on, with a finger, a pen or the
// mouse. A moment after the hand stops, the sheet is read: the strokes turn into the printed
// formula, where and as large as they were written, and the hand can go on beside it, write
// into its empty places, cross symbols out or write over them. The whole sheet is read anew
// each time, on a worker thread; reading begins as soon as the pen is lifted, so that the
// result is usually there when the pause ends.
public sealed partial class MainView
{
    private const double InkPen = 2.6, ReadAfterMilliseconds = 850, BeginAfterMilliseconds = 220;
    private bool handwriting;
    private Button handwritingButton = null!;
    private Canvas? inkSheet;
    private FormulaView? sheetFormula;
    // The frame holds the paper and, under it, the strip.
    private Grid? sheetFrame;
    private Border? sheetStrip;
    private TextBlock? sheetHint;
    private FormulaPlacement? sheetPlacement;
    private readonly List<InkStroke> inkStrokes = new();
    private readonly List<Polyline> inkShapes = new();
    private List<InkPoint>? inkPoints;
    private Polyline? inkShape;
    private uint? inkPointer;
    private int inkVersion;
    private Task<HandwritingRecognizer>? recognizerLoad;
    private CancellationTokenSource? reading;
    private Task<HandwritingReading>? readingTask;
    private int readingVersion = -1;
    // What the reading in progress was given, kept to ask for its other readings afterwards.
    private HandwritingPage? readPage;
    private InkStroke[] readStrokes = Array.Empty<InkStroke>();
    private CancellationTokenSource? choosing;
    // The other formulas the last reading may be, and the formula on the sheet they belong to.
    private List<string> sheetReadings = new();
    private string? sheetReadingsFor;
    private readonly DispatcherTimer inkPause = new() { Interval = TimeSpan.FromMilliseconds(ReadAfterMilliseconds) };
    private readonly DispatcherTimer inkLift = new() { Interval = TimeSpan.FromMilliseconds(BeginAfterMilliseconds) };
    private bool inkTimersAttached;
    // The view of the paper on its way to where the formula shows.
    private readonly DispatcherTimer viewTween = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private SheetView tweenFrom, tweenTo;
    private long tweenStarted;
    // Where the caret stands on the paper; and the formula a reading put there, with the caret
    // it left: a caret that typing moved since is followed, one that a reading left is not.
    private double? sheetCaretX;
    private string? readSource;
    private int readCaret = -1;

    // The sheet can be moved and enlarged like paper under the hand. Strokes and the formula
    // are kept in the units of the paper, so reading does not depend on the view.
    private Canvas? inkPaper;
    private Microsoft.UI.Xaml.Shapes.Path? inkGrid;
    private readonly CompositeTransform inkView = new();
    private uint? panPointer;
    private Windows.Foundation.Point panFrom;
    private double panX, panY;
    private readonly Dictionary<uint, Windows.Foundation.Point> inkTouches = new();
    private (double Distance, Windows.Foundation.Point Centre, double Scale, double X, double Y)? pinch;
    private readonly HashSet<uint> spentTouches = new();
    private const double GridStep = 24, SmallestView = SheetLayout.SmallestView, LargestView = SheetLayout.LargestView;

    private InkPoint OnPaper(Windows.Foundation.Point point) => new((point.X - inkView.TranslateX) / inkView.ScaleX, (point.Y - inkView.TranslateY) / inkView.ScaleY);

    private void SetView(double scale, double x, double y)
    {
        inkView.ScaleX = inkView.ScaleY = Math.Clamp(scale, SmallestView, LargestView);
        inkView.TranslateX = x; inkView.TranslateY = y;
        DrawGrid();
    }

    // Enlarges or reduces the view around a point of the sheet, which stays where it is.
    private void ZoomAt(Windows.Foundation.Point centre, double factor)
    {
        double from = inkView.ScaleX, to = Math.Clamp(from * factor, SmallestView, LargestView);
        SetView(to, centre.X - (centre.X - inkView.TranslateX) * to / from, centre.Y - (centre.Y - inkView.TranslateY) * to / from);
    }

    // Faint squares, like the paper of an exercise book; they move and grow with the writing.
    private void DrawGrid()
    {
        if (inkSheet == null || inkGrid == null || inkSheet.ActualWidth <= 0) return;
        var from = OnPaper(new Windows.Foundation.Point(0, 0)); var to = OnPaper(new Windows.Foundation.Point(inkSheet.ActualWidth, inkSheet.ActualHeight));
        var lines = new PathGeometry();
        void Line(double x0, double y0, double x1, double y1)
        {
            var figure = new PathFigure { StartPoint = new(x0, y0), IsClosed = false, IsFilled = false };
            figure.Segments.Add(new LineSegment { Point = new(x1, y1) });
            lines.Figures.Add(figure);
        }
        for (double x = Math.Floor(from.X / GridStep) * GridStep; x <= to.X; x += GridStep) Line(x, from.Y, x, to.Y);
        for (double y = Math.Floor(from.Y / GridStep) * GridStep; y <= to.Y; y += GridStep) Line(from.X, y, to.X, y);
        inkGrid.Data = lines;
        inkGrid.StrokeThickness = 1 / inkView.ScaleX;
        inkSheet.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, inkSheet.ActualWidth, inkSheet.ActualHeight) };
    }

    private void OnInkWheel(object sender, PointerRoutedEventArgs e)
    {
        if (inkSheet == null) return;
        var point = e.GetCurrentPoint(inkSheet);
        viewTween.Stop();
        ZoomAt(point.Position, Math.Pow(2, point.Properties.MouseWheelDelta / 480.0));
        e.Handled = true;
    }

    // Two fingers move and resize the paper; the stroke the first finger began is not writing.
    private void BeginPinch()
    {
        viewTween.Stop();
        if (inkShape != null) { inkPaper?.Children.Remove(inkShape); inkShapes.Remove(inkShape); }
        inkPoints = null; inkShape = null; inkPointer = null;
        var points = inkTouches.Values.Take(2).ToArray();
        double dx = points[1].X - points[0].X, dy = points[1].Y - points[0].Y;
        pinch = (Math.Max(1, Math.Sqrt(dx * dx + dy * dy)), new((points[0].X + points[1].X) / 2, (points[0].Y + points[1].Y) / 2), inkView.ScaleX, inkView.TranslateX, inkView.TranslateY);
        foreach (uint id in inkTouches.Keys) spentTouches.Add(id);
    }

    private void MovePinch()
    {
        if (pinch is not { } start || inkTouches.Count < 2) return;
        var points = inkTouches.Values.Take(2).ToArray();
        double dx = points[1].X - points[0].X, dy = points[1].Y - points[0].Y;
        double scale = Math.Clamp(start.Scale * Math.Sqrt(dx * dx + dy * dy) / start.Distance, SmallestView, LargestView), ratio = scale / start.Scale;
        double cx = (points[0].X + points[1].X) / 2, cy = (points[0].Y + points[1].Y) / 2;
        SetView(scale, cx - (start.Centre.X - start.X) * ratio, cy - (start.Centre.Y - start.Y) * ratio);
    }

    /// <summary>Shows the paper as it lay at first.</summary>
    private void ResetView()
    {
        // The two taps that asked for this are not decimal points.
        while (inkStrokes.Count > 0 && inkStrokes[^1].Length < 2 && RemoveLastStroke()) { }
        // The paper as it lay at first, or as near to that as shows the formula.
        var plain = new SheetView(1, 0, 0);
        MoveView(inkSheet != null && SheetFormulaBox() is { } box ? SheetLayout.Reveal(plain, inkSheet.ActualWidth, inkSheet.ActualHeight, box, null, TitleInset) : plain);
    }

    private static bool HandwritingAvailable => HandwritingRecognizer.IsSupported();
    private double SheetBaseSize => 32 * layout.FormulaScale;
    // In symbolic calculation a letter is a variable; an o or an l would be read for a zero or a one.
    private string HandwritingLetters => workspace.Session.Mode == CalculationMode.Symbolic ? "abcdefghikmnpqrstuvwxyz" : "ei";

    private void ToggleHandwriting()
    {
        if (!HandwritingAvailable) return;
        handwriting = !handwriting;
        if (handwriting)
        {
            // The model takes about a second to load: begin before the first stroke.
            recognizerLoad ??= Task.Run(() => { var recognizer = new HandwritingRecognizer(); recognizer.Warm(); return recognizer; });
            sheetPlacement = null;
        }
        else
        {
            EraseSheet();
            var load = recognizerLoad; recognizerLoad = null;
            // Several hundred megabytes: released as soon as the sheet is put away.
            load?.ContinueWith(task => { if (task.Status == TaskStatus.RanToCompletion) task.Result.Dispose(); }, TaskScheduler.Default);
        }
        ShowInkSheet();
        Refresh();
        // The keyboard keeps writing into the formula, at the caret the sheet shows.
        ActiveInput.Focus(FocusState.Programmatic);
    }

    // The sheet lies over the paper and takes its place while handwriting is on.
    private void ShowInkSheet()
    {
        if (!inkTimersAttached)
        {
            inkTimersAttached = true;
            viewTween.Tick += (_, _) => OnViewTween();
            inkLift.Tick += (_, _) => { inkLift.Stop(); BeginReading(); };
            inkPause.Tick += async (_, _) => { inkPause.Stop(); await FinishReadingAsync(); };
        }
        if (formulaScroll == null) return;
        formulaScroll.Opacity = handwriting ? 0 : 1;
        formulaScroll.IsHitTestVisible = !handwriting;
        if (!handwriting)
        {
            if (sheetFrame != null) formulaStage.Children.Remove(sheetFrame);
            sheetFrame = null; sheetStrip = null; inkSheet = null; inkPaper = null; inkGrid = null; sheetFormula = null; sheetHint = null;
            inkTouches.Clear(); spentTouches.Clear(); pinch = null; panPointer = null; viewTween.Stop();
            return;
        }
        if (sheetFrame != null && formulaStage.Children.Contains(sheetFrame)) return;
        // The paper above, and under it a strip for what does not belong to the writing.
        sheetFrame = new Grid();
        sheetFrame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        sheetFrame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        sheetFrame.SizeChanged += (_, _) => RenderStrip();
        sheetStrip = new Border
        {
            BorderBrush = SystemBrush("separatorColor"), BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 6, 16, 8),
            Visibility = Visibility.Collapsed
        };
        Grid.SetRow(sheetStrip, 1);
        sheetFrame.Children.Add(sheetStrip);
        inkSheet = new Canvas { Background = TransparentBrush() };
        AutomationProperties.SetName(inkSheet, "手写区");
        inkSheet.PointerPressed += OnInkPressed;
        inkSheet.PointerMoved += OnInkMoved;
        inkSheet.PointerReleased += OnInkReleased;
        inkSheet.PointerCanceled += OnInkReleased;
        inkSheet.PointerCaptureLost += (_, e) => { if (inkPointer == e.Pointer.PointerId) EndStroke(); };
        inkSheet.PointerWheelChanged += OnInkWheel;
        inkSheet.DoubleTapped += (_, e) => { ResetView(); e.Handled = true; };
        inkSheet.ContextRequested += (_, e) => e.Handled = true;
        // The paper that shows grew or shrank, with the window or with the strip under it.
        inkSheet.SizeChanged += (_, _) => { DrawGrid(); RenderSheet(); RevealFormula(false); };
        inkPaper = new Canvas { RenderTransform = inkView, IsHitTestVisible = false };
        inkGrid = new Microsoft.UI.Xaml.Shapes.Path { Stroke = SystemBrush("separatorColor"), Opacity = .45, IsHitTestVisible = false };
        inkPaper.Children.Add(inkGrid);
        inkSheet.Children.Add(inkPaper);
        sheetFrame.Children.Add(inkSheet);
        formulaStage.Children.Add(sheetFrame);
        sheetFormula = null; sheetHint = null;
        // Strokes that were on the sheet before the surface was rebuilt.
        inkShapes.Clear();
        foreach (var stroke in inkStrokes) inkPaper.Children.Add(Shape(stroke.Points));
        DrawGrid();
        RenderSheet();
    }

    private Polyline Shape(IEnumerable<InkPoint> points)
    {
        var shape = new Polyline
        {
            Stroke = SystemBrush("labelColor"), StrokeThickness = InkPen, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        };
        foreach (var point in points) shape.Points.Add(new Windows.Foundation.Point(point.X, point.Y));
        // A dot is a stroke too: a line to itself is drawn as a round point.
        if (shape.Points.Count == 1) shape.Points.Add(shape.Points[0]);
        inkShapes.Add(shape);
        return shape;
    }

    private void OnInkPressed(object sender, PointerRoutedEventArgs e)
    {
        if (inkSheet == null || inkPaper == null || dialogOpen) return;
        var point = e.GetCurrentPoint(inkSheet);
        bool mouse = e.Pointer.PointerDeviceType == PointerDeviceType.Mouse;
        if (mouse && (point.Properties.IsRightButtonPressed || point.Properties.IsMiddleButtonPressed))
        {
            // The right or the middle button drags the paper.
            panPointer = e.Pointer.PointerId; panFrom = point.Position; panX = inkView.TranslateX; panY = inkView.TranslateY;
            inkSheet.CapturePointer(e.Pointer); e.Handled = true;
            return;
        }
        if (mouse && !point.Properties.IsLeftButtonPressed) return;
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch)
        {
            inkTouches[e.Pointer.PointerId] = point.Position;
            if (inkTouches.Count >= 2) { inkSheet.CapturePointer(e.Pointer); BeginPinch(); e.Handled = true; return; }
        }
        if (inkPointer != null) return;
        // The hand is writing again: the paper stays where it is, and what was being read is out of date.
        viewTween.Stop();
        inkLift.Stop(); inkPause.Stop(); inkVersion++; reading?.Cancel(); choosing?.Cancel();
        if (notification != null) { notification = null; UpdateStatus(); }
        if (sheetHint != null) sheetHint.Visibility = Visibility.Collapsed;
        inkPointer = e.Pointer.PointerId;
        inkPoints = new List<InkPoint> { OnPaper(point.Position) };
        inkShape = Shape(inkPoints);
        inkPaper.Children.Add(inkShape);
        inkSheet.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnInkMoved(object sender, PointerRoutedEventArgs e)
    {
        if (inkSheet == null) return;
        var position = e.GetCurrentPoint(inkSheet).Position;
        if (panPointer == e.Pointer.PointerId) { SetView(inkView.ScaleX, panX + position.X - panFrom.X, panY + position.Y - panFrom.Y); e.Handled = true; return; }
        if (inkTouches.ContainsKey(e.Pointer.PointerId)) inkTouches[e.Pointer.PointerId] = position;
        if (pinch != null) { MovePinch(); e.Handled = true; return; }
        if (inkPoints == null || inkShape == null || inkPointer != e.Pointer.PointerId) return;
        var next = OnPaper(position); var last = inkPoints[^1];
        if (Math.Abs(next.X - last.X) + Math.Abs(next.Y - last.Y) < .6 / inkView.ScaleX) return;
        inkPoints.Add(next);
        if (inkPoints.Count == 2) inkShape.Points.RemoveAt(1);
        inkShape.Points.Add(new Windows.Foundation.Point(next.X, next.Y));
        e.Handled = true;
    }

    private void OnInkReleased(object sender, PointerRoutedEventArgs e)
    {
        uint id = e.Pointer.PointerId;
        inkSheet?.ReleasePointerCapture(e.Pointer);
        if (panPointer == id) { panPointer = null; e.Handled = true; return; }
        inkTouches.Remove(id);
        if (pinch != null && inkTouches.Count < 2) pinch = null;
        // A finger that moved the paper does not write when the other is lifted.
        if (spentTouches.Remove(id)) { e.Handled = true; return; }
        if (inkPointer != id) return;
        EndStroke();
        e.Handled = true;
    }

    private void EndStroke()
    {
        if (inkPoints == null) return;
        var stroke = new InkStroke(inkPoints, InkPen); var shape = inkShape;
        inkPoints = null; inkShape = null; inkPointer = null;
        // A tap is not a decimal point on an empty sheet, nor on the printed formula, where
        // it puts the caret. Among strokes that are still ink it is a dot of the writing.
        bool tap = stroke.Length < 1.5 && inkStrokes.Count == 0;
        if (tap && (sheetFormula?.Visibility != Visibility.Visible || PlaceSheetCaret(stroke.Points[0])))
        {
            if (shape != null) { inkPaper?.Children.Remove(shape); inkShapes.Remove(shape); }
            if (sheetFormula?.Visibility != Visibility.Visible) RenderSheet();
            return;
        }
        inkStrokes.Add(stroke);
        inkLift.Stop(); inkLift.Start(); inkPause.Stop(); inkPause.Start();
    }

    // Puts the caret where the printed formula was tapped. False when the tap was beside it.
    private bool PlaceSheetCaret(InkPoint point)
    {
        if (sheetFormula?.Layout is not { } printed || sheetPlacement is not { } place || caretMap == null) return false;
        var box = HandwritingPlacement.InkBox(printed);
        double reach = .25 * box.Height;
        if (!new InkBounds(place.X + box.Left - reach, place.Y + box.Top - reach, place.X + box.Right + reach, place.Y + box.Bottom + reach).Contains(point.X, point.Y)) return false;
        // The same formula is laid out on the paper under the sheet: a stop of this layout is one of that.
        SelectFormulaCaret(caretMap.FromGeometry(printed.HitTest(point.X - place.X, point.Y - place.Y)));
        ActiveInput.Focus(FocusState.Programmatic);
        return true;
    }

    // Shows the caret, the selection and the scope of the editor on the formula of the sheet.
    private void UpdateSheetCaret()
    {
        if (!handwriting || sheetFormula is not { Layout: { } printed } || sheetFormula.Visibility != Visibility.Visible) return;
        int length = ActiveInput.SelectionLength;
        var stop = caretMap == null || workspace.Session.DraftIsSolved || length > 0 ? null : formulaCaret?.Geometry;
        var shown = stop == null ? null : printed.Carets.FirstOrDefault(c => c.Offset == stop.Offset && c.Row.Equals(stop.Row));
        sheetFormula.ShowCaret(shown);
        sheetCaretX = shown != null && sheetPlacement is { } place ? place.X + shown.X : null;
        // The paper lays the formula out at another size.
        double scale = inputFormula?.Layout is { Width: > 0 } paper ? printed.Width / paper.Width : 1;
        var selected = caretMap == null || length == 0 ? Array.Empty<TexRect>()
            : caretMap.SelectionBounds(SelectionStart, length).Select(r => new TexRect(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale)).ToArray();
        sheetFormula.ShowSelection(selected, SystemColor("selectedTextBackgroundColor"));
        var region = length == 0 && formulaEdit?.IsScoped == true ? formulaCaret?.Region : null;
        sheetFormula.ShowScope(region == null ? null : new TexSpan(region.TexStart, region.TexLength), SystemColor("secondaryLabelColor"));
        // A caret that typing moved is kept in sight; after a reading the formula is, as far as the view allows.
        bool read = workspace.Session.Draft == readSource;
        if (read && readCaret < 0) readCaret = CaretPosition;
        RevealFormula(typing: !(read && CaretPosition == readCaret));
    }

    private void EraseSheet()
    {
        inkLift.Stop(); inkPause.Stop(); inkVersion++; reading?.Cancel(); choosing?.Cancel();
        inkPoints = null; inkShape = null; inkPointer = null;
        foreach (var shape in inkShapes) inkPaper?.Children.Remove(shape);
        inkShapes.Clear(); inkStrokes.Clear();
        sheetReadings.Clear(); sheetReadingsFor = null;
    }

    /// <summary>Takes back the last stroke, when there is one.</summary>
    private bool RemoveLastStroke()
    {
        if (!handwriting || inkStrokes.Count == 0 || inkPoints != null) return false;
        inkVersion++; reading?.Cancel(); choosing?.Cancel();
        inkStrokes.RemoveAt(inkStrokes.Count - 1);
        inkPaper?.Children.Remove(inkShapes[^1]); inkShapes.RemoveAt(inkShapes.Count - 1);
        inkLift.Stop(); inkPause.Stop();
        if (inkStrokes.Count > 0) { inkLift.Start(); inkPause.Start(); }
        return true;
    }

    private HandwritingPage SheetPage() => new()
    {
        Layout = sheetFormula?.Visibility == Visibility.Visible ? sheetFormula.Layout : null,
        OriginX = sheetPlacement?.X ?? 0, OriginY = sheetPlacement?.Y ?? 0, Letters = HandwritingLetters
    };

    // Reading starts on a worker thread as soon as the pen is lifted.
    private void BeginReading()
    {
        if (!handwriting || inkStrokes.Count == 0 || recognizerLoad == null || readingVersion == inkVersion && readingTask != null) return;
        reading?.Cancel();
        var source = reading = new CancellationTokenSource();
        var page = SheetPage(); var strokes = inkStrokes.ToArray(); var load = recognizerLoad;
        readingVersion = inkVersion; readPage = page; readStrokes = strokes;
        readingTask = Task.Run(async () =>
        {
            var recognizer = await load;
            return HandwritingReader.Read(page, strokes, (picture, request) => recognizer.Recognize(picture, request, source.Token));
        }, source.Token);
    }

    private async Task FinishReadingAsync()
    {
        if (!handwriting || inkStrokes.Count == 0 || inkPoints != null) return;
        BeginReading();
        if (readingTask == null) return;
        int version = inkVersion; var task = readingTask;
        if (!task.IsCompleted) { notification = "正在识别手写…"; UpdateStatus(); }
        HandwritingReading result;
        try { result = await task; }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (ex is Microsoft.ML.OnnxRuntime.OnnxRuntimeException or IOException or InvalidDataException or InvalidOperationException)
        {
            if (version == inkVersion) { notification = "手写识别出错：" + ex.Message; UpdateStatus(); }
            return;
        }
        // The hand went on, or the sheet was put away, while the model was reading.
        if (version != inkVersion || !handwriting || inkSheet == null) return;
        if (!result.Success)
        {
            notification = "没有认出这个算式。可以接着写、改写，或按 DEL 撤回最后一笔。"; UpdateStatus();
            return;
        }
        var page = readPage; var strokes = readStrokes;
        ApplyReading(result);
        if (page != null) _ = FindOtherReadingsAsync(page, strokes, result.Source);
    }

    // The formula is on the sheet; what else the writing may have been is looked for
    // afterwards, and offered beside it. The picture is still encoded, so this costs the
    // text of a few readings, and it stops as soon as the pen is put down again.
    private async Task FindOtherReadingsAsync(HandwritingPage page, InkStroke[] strokes, string chosen)
    {
        if (recognizerLoad is not { } load) return;
        choosing?.Cancel();
        var source = choosing = new CancellationTokenSource();
        int version = inkVersion;
        HandwritingReading others;
        try
        {
            others = await Task.Run(async () =>
            {
                var recognizer = await load;
                return HandwritingReader.Read(page, strokes, (picture, request) => recognizer.Recognize(picture, request, source.Token), also: 2);
            }, source.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or IOException or InvalidDataException or InvalidOperationException) { return; }
        if (version != inkVersion || !handwriting || workspace.Session.Draft != chosen || !others.Success) return;
        sheetReadings = others.Alternatives.Prepend(others.Source).Where(reading => reading != chosen).Distinct().Take(2).ToList();
        sheetReadingsFor = chosen;
        RenderStrip();
    }

    // Takes another reading for the formula. The one that stood there becomes one to go back to.
    private void ChooseReading(string reading)
    {
        string current = workspace.Session.Draft;
        var printed = sheetFormula?.Visibility == Visibility.Visible ? sheetFormula.Layout : null;
        var others = sheetReadings.Where(other => other != reading).Prepend(current).Distinct().Take(2).ToList();
        workspace.Edit(reading, WorkspaceEditContext.Automatic);
        SyncInput();
        // It stands where the other stood, as large as that was.
        if (printed != null && sheetPlacement is { } at)
        {
            var box = HandwritingPlacement.InkBox(printed);
            sheetPlacement = PlaceOnSheet(reading, new InkBounds(at.X + box.Left, at.Y + box.Top, at.X + box.Right, at.Y + box.Bottom));
        }
        sheetReadings = others; sheetReadingsFor = reading;
        readSource = reading; readCaret = -1;
        Refresh(); QueueSave();
        ActiveInput.Focus(FocusState.Programmatic);
    }


    private void ApplyReading(HandwritingReading result)
    {
        // What the new formula replaces on the sheet: the ink, and the print that stood there.
        var oldLayout = sheetFormula?.Visibility == Visibility.Visible ? sheetFormula.Layout : null;
        var oldPlace = sheetPlacement;
        InkBounds? written = null;
        foreach (var stroke in result.Ink) written = written?.Union(stroke.Bounds) ?? stroke.Bounds;
        if (oldLayout != null && oldPlace is { } at)
        {
            var box = HandwritingPlacement.InkBox(oldLayout);
            var print = new InkBounds(at.X + box.Left, at.Y + box.Top, at.X + box.Right, at.Y + box.Bottom);
            written = written?.Union(print) ?? print;
        }
        notification = null;
        workspace.Edit(result.Source, WorkspaceEditContext.Automatic);
        SyncInput();
        var ink = result.Ink;
        foreach (var shape in inkShapes) inkPaper?.Children.Remove(shape);
        inkShapes.Clear(); inkStrokes.Clear(); inkVersion++;
        if (written is { } area && result.Source.Length > 0) sheetPlacement = PlaceOnSheet(result.Source, area);
        var next = sheetPlacement;
        // The strokes turn into the symbols they were read as.
        pendingMorph = frame => InkMorph.Create(
            oldLayout != null && oldPlace is { } old && next is { } now ? FormulaFrame.FromLayout(oldLayout).Transform(1, old.X - now.X, old.Y - now.Y) : null,
            frame, ink.Select(stroke => stroke.Transform(1, -(next?.X ?? 0), -(next?.Y ?? 0))).ToList());
        readSource = result.Source; readCaret = -1;
        Refresh();
        QueueSave();
        pendingMorph = null;
        if (result.Evaluate) _ = CalculateAsync();
    }

    private Func<FormulaFrame, FormulaTransition?>? pendingMorph;

    private string SheetLatex(string source) =>
        ExpressionPreview.Create(source, workspace.Session.Mode == CalculationMode.Symbolic).Formula.Latex;

    private FormulaPlacement PlaceOnSheet(string source, InkBounds written)
    {
        var unit = new FormulaView();
        unit.SetFormula(SheetLatex(source), SheetBaseSize, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor());
        return HandwritingPlacement.Place(unit.Layout!, SheetBaseSize, written, RoomOnPaper(true), RoomOnPaper(false));
    }

    // How large a formula may be set: no larger than the paper that shows. Where the writer
    // looks closely at a part, that part sets no limit.
    private double RoomOnPaper(bool across) => inkSheet == null || inkView.ScaleX > 1 ? double.PositiveInfinity
        : Math.Max(40, (across ? inkSheet.ActualWidth : inkSheet.ActualHeight - TitleInset) - 2 * SheetLayout.Margin) / inkView.ScaleX;

    // Draws the formula of the draft on the sheet, with its value or its result below.
    private void RenderSheet()
    {
        if (!handwriting || inkSheet == null || inkSheet.ActualWidth <= 0) return;
        string source = workspace.Session.Draft;
        if (sheetHint == null)
        {
            sheetHint = Text("在这里手写算式\n滚轮或双指缩放，右键或双指拖动纸面，双击复位", 13 * layout.ChromeScale, true);
            sheetHint.IsHitTestVisible = false; Canvas.SetLeft(sheetHint, 24);
            inkSheet.Children.Insert(0, sheetHint);
        }
        // In the middle of the paper that can be written on, under the title bar.
        Canvas.SetTop(sheetHint, Math.Max(0, TitleInset + (inkSheet.ActualHeight - TitleInset) / 2 - 16));
        sheetHint.Visibility = source.Length == 0 && inkStrokes.Count == 0 && inkPoints == null ? Visibility.Visible : Visibility.Collapsed;
        if (sheetFormula == null)
        {
            sheetFormula = new FormulaView { IsHitTestVisible = false };
            inkPaper!.Children.Add(sheetFormula);
        }
        try
        {
            if (source.Length == 0 || !ExpressionPreview.IsMathCandidate(source)) { sheetFormula.Visibility = Visibility.Collapsed; sheetPlacement = null; }
            else
            {
                string latex = SheetLatex(source);
                // A formula that came from the keypad, or from before the mode was entered,
                // stands at the left, a little larger than on the paper.
                if (sheetPlacement == null)
                {
                    var unit = new FormulaView();
                    unit.SetFormula(latex, SheetBaseSize, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor());
                    var corner = OnPaper(new Windows.Foundation.Point(24, TitleInset + (inkSheet.ActualHeight - TitleInset) * .45));
                    double height = HandwritingPlacement.InkBox(unit.Layout!).Height * 1.3;
                    sheetPlacement = HandwritingPlacement.Place(unit.Layout!, SheetBaseSize,
                        new InkBounds(corner.X, corner.Y - height / 2, corner.X + 1, corner.Y + height / 2), RoomOnPaper(true), RoomOnPaper(false));
                }
                var place = sheetPlacement.Value;
                bool changed = sheetFormula.Latex != latex || sheetFormula.Visibility != Visibility.Visible || pendingMorph != null;
                sheetFormula.Visibility = Visibility.Visible;
                sheetFormula.SetFormula(latex, place.FontSize, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor(),
                    animate: changed && pendingMorph == null, morph: pendingMorph);
                // The origin of the layout lies three units inside the view.
                Canvas.SetLeft(sheetFormula, place.X - 3); Canvas.SetTop(sheetFormula, place.Y - 3);
            }
        }
        catch (Exception ex) when (ex is TexParseException or MathException or ArgumentException or InvalidOperationException) { sheetFormula.Visibility = Visibility.Collapsed; }
        RenderStrip();
    }


    // The strip under the paper holds what does not belong to the writing: the value of the
    // formula at its left and, at its right, the other readings; these take a line of their
    // own over a result that leaves them no room. The strip is as tall as what it holds, so
    // nothing lies over the paper and nothing is cut off. A result too tall for it is set
    // smaller, a result too wide is scrolled.
    private void RenderStrip()
    {
        if (!handwriting || sheetStrip == null || sheetFrame == null || sheetFrame.ActualWidth <= 0) return;
        // The other readings belong to the formula as it was read: any other change of it puts them away.
        if (sheetReadingsFor != workspace.Session.Draft) { sheetReadings.Clear(); sheetReadingsFor = null; }
        double type = layout.FormulaScale, line = 24 * type * 1.5;
        double available = Math.Max(0, sheetFrame.ActualWidth - sheetStrip.Padding.Left - sheetStrip.Padding.Right);
        var choices = Choices();
        double choicesWidth = 0, choicesHeight = 0;
        if (choices != null)
        {
            choices.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            choicesWidth = choices.DesiredSize.Width; choicesHeight = choices.DesiredSize.Height;
        }
        // The value while the formula is being written, fainter; the result once it was asked for.
        var value = workspace.DisplayResult ?? (showPreview ? workspace.Preview : null);
        bool solved = workspace.DisplayResult != null;
        FormulaView? Result(double size)
        {
            if (value == null) return null;
            try
            {
                var view = new FormulaView { Opacity = solved ? 1 : .75 };
                view.SetFormula("= " + new ExpressionTexFormatter().Format(value.Expression, true, true).Latex, size,
                    SystemColor(solved ? "labelColor" : "secondaryLabelColor"), SystemColor("controlAccentColor"), SlotColor());
                AutomationProperties.SetName(view, (solved ? "结果 " : "预计算结果 ") + value.DisplayText);
                return view;
            }
            catch (Exception ex) when (ex is TexParseException or ArgumentException or InvalidOperationException) { return null; }
        }
        double size = (solved ? 30 : 24) * type;
        var result = Result(size);
        bool beside = choices == null || SheetLayout.Beside(result?.Width ?? 0, choicesWidth, available);
        // The strip takes less than half of the sheet: the paper is what the sheet is for.
        double limit = Math.Max(line, sheetFrame.ActualHeight * .45 - (beside ? 0 : choicesHeight + 6));
        if (result != null && result.Height > limit) result = Result(size * SheetLayout.ResultScale(result.Height, limit)) ?? result;

        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (result != null)
        {
            var scroll = FormulaLine(result);
            scroll.HorizontalAlignment = HorizontalAlignment.Left; scroll.VerticalAlignment = VerticalAlignment.Center; scroll.MaxHeight = limit;
            if (result.Height > limit) { scroll.VerticalScrollMode = ScrollMode.Enabled; scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
            Grid.SetRow(scroll, 1);
            content.Children.Add(scroll);
        }
        if (choices != null)
        {
            FrameworkElement row = choicesWidth > available ? FormulaLine(choices) : choices;
            row.VerticalAlignment = VerticalAlignment.Center;
            if (!beside) { Grid.SetColumnSpan(row, 2); row.HorizontalAlignment = HorizontalAlignment.Left; row.Margin = new Thickness(0, 0, 0, 6); }
            else
            {
                Grid.SetRow(row, 1);
                if (result == null) row.HorizontalAlignment = HorizontalAlignment.Left;
                else { Grid.SetColumn(row, 1); row.Margin = new Thickness(SheetLayout.Gap, 0, 0, 0); }
            }
            content.Children.Add(row);
        }
        sheetStrip.Child = content;
        // With nothing to hold, the strip is not there: the paper has the whole sheet.
        sheetStrip.Visibility = result != null || choices != null ? Visibility.Visible : Visibility.Collapsed;
    }

    // The other readings, as small formulas to press.
    private StackPanel? Choices()
    {
        if (sheetReadings.Count == 0) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var caption = Text("也可能是", 12 * layout.ChromeScale, true);
        caption.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(caption);
        foreach (string reading in sheetReadings)
        {
            FormulaView face;
            try
            {
                face = new FormulaView { IsHitTestVisible = false };
                face.SetFormula(SheetLatex(reading), 17 * layout.FormulaScale, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor());
            }
            catch (Exception ex) when (ex is TexParseException or MathException or ArgumentException or InvalidOperationException) { continue; }
            string chosen = reading;
            var choice = Button("", () => ChooseReading(chosen), "改成 " + face.Latex, quiet: false);
            choice.Content = face; choice.Padding = new Thickness(10, 4, 10, 4);
            row.Children.Add(choice);
        }
        return row.Children.Count < 2 ? null : row;
    }

    // The formula on the paper, in the units of the paper.
    private InkBounds? SheetFormulaBox()
    {
        if (sheetFormula is not { Visibility: Visibility.Visible, Layout: { } printed } || sheetPlacement is not { } place) return null;
        var box = HandwritingPlacement.InkBox(printed);
        return new InkBounds(place.X + box.Left, place.Y + box.Top, place.X + box.Right, place.Y + box.Bottom);
    }

    // Brings the formula into sight after it changed, or after the paper that shows changed
    // its size: by as much as it is cut off, and no more. The paper does not move under a
    // pen that is writing.
    private void RevealFormula(bool typing)
    {
        if (inkSheet == null || inkSheet.ActualWidth <= 0 || inkPoints != null || inkStrokes.Count > 0 || panPointer != null || pinch != null) return;
        if (SheetFormulaBox() is not { } box) return;
        var from = viewTween.IsEnabled ? tweenTo : new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY);
        MoveView(SheetLayout.Reveal(from, inkSheet.ActualWidth, inkSheet.ActualHeight, box, typing ? sheetCaretX : null, TitleInset));
    }

    // Moves the view over a moment, so that the eye can follow the paper.
    private void MoveView(SheetView to)
    {
        var from = new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY);
        if (Math.Abs(from.Scale - to.Scale) < 1e-4 && Math.Abs(from.X - to.X) < .25 && Math.Abs(from.Y - to.Y) < .25) { viewTween.Stop(); return; }
        if (MotionPreferences.ReduceMotion) { viewTween.Stop(); SetView(to.Scale, to.X, to.Y); return; }
        tweenFrom = from; tweenTo = to; tweenStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        viewTween.Start();
    }

    private void OnViewTween()
    {
        double t = Math.Min(1, System.Diagnostics.Stopwatch.GetElapsedTime(tweenStarted).TotalMilliseconds / 180), eased = 1 - Math.Pow(1 - t, 3);
        SetView(tweenFrom.Scale + (tweenTo.Scale - tweenFrom.Scale) * eased, tweenFrom.X + (tweenTo.X - tweenFrom.X) * eased, tweenFrom.Y + (tweenTo.Y - tweenFrom.Y) * eased);
        if (t >= 1) viewTween.Stop();
    }

    // The three ways to enter a formula; the one that is not in plain sight is a link.
    private TextBlock InputWays(double size)
    {
        var line = Text("", size, true);
        if (!HandwritingAvailable)
        {
            line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "键盘、按键都可以" });
            return line;
        }
        line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "键盘、按键、" });
        var link = new Microsoft.UI.Xaml.Documents.Hyperlink { Foreground = SystemBrush("controlAccentColor") };
        link.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "手写" });
        link.Click += (_, _) => ToggleHandwriting();
        line.Inlines.Add(link);
        line.Inlines.Add(new Microsoft.UI.Xaml.Documents.Run { Text = "都可以" });
        return line;
    }
}
