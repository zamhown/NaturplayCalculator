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
using NaturplayCalculator.Input;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Animation;
using NaturplayCalculator.Presentation.Handwriting;
using NaturplayCalculator.Presentation.Layout;

namespace NaturplayCalculator.Desktop;

// Handwriting. The paper is a sheet to write on, with a finger, a pen or the
// mouse. A moment after the hand stops, the sheet is read: the strokes turn into the printed
// formula, where and as large as they were written, and the hand can go on beside it, write
// into its empty places, cross symbols out or write over them. The whole sheet is read anew
// each time, on a worker thread; reading begins as soon as the pen is lifted, so that the
// result is usually there when the pause ends.
public sealed partial class MainView
{
    private const double InkPen = 2.6, ReadAfterMilliseconds = 850, BeginAfterMilliseconds = 220;
    private Canvas? inkSheet;
    private FormulaView? sheetFormula;
    // The frame holds the paper and, under it, the strip.
    private Grid? sheetFrame;
    private Border? sheetStrip;
    private StackPanel? sheetWelcome;
    // Where the formula stands on the paper. A formula that is written on, typed into or read
    // again keeps its place; one that takes the place of another has none, and is given one.
    private FormulaPlacement? sheetPlacement, shownPlacement;
    private double? fittedScale;
    private SheetView? restView;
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
    private Task? choosingTask;
    // The other formulas the last reading may be, and the formula on the sheet they belong to.
    private List<string> sheetReadings = new();
    private string? sheetReadingsFor;
    private readonly DispatcherTimer inkPause = new() { Interval = TimeSpan.FromMilliseconds(ReadAfterMilliseconds) };
    private readonly DispatcherTimer inkLift = new() { Interval = TimeSpan.FromMilliseconds(BeginAfterMilliseconds) };
    private readonly DispatcherTimer inkRest = new() { Interval = TimeSpan.FromMinutes(3) };
    private bool inkTimersAttached;
    // The view of the paper on its way to where the formula shows.
    private readonly DispatcherTimer viewTween = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private SheetView tweenFrom, tweenTo;
    private long tweenStarted;
    // Where the caret stands on the paper; and the formula a reading put there, with the caret
    // it left: a caret that typing moved since is followed, one that a reading left is not.
    private InkBounds? sheetCaret;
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
    private bool panMenu;
    private readonly Dictionary<uint, Windows.Foundation.Point> inkTouches = new();
    private (double Distance, Windows.Foundation.Point Centre, double Scale, double X, double Y)? pinch;
    private readonly HashSet<uint> spentTouches = new();
    private const double GridStep = 24, SmallestView = SheetLayout.SmallestView, LargestView = SheetLayout.LargestView, ReadableType = 24;

    private InkPoint OnPaper(Windows.Foundation.Point point) => new((point.X - inkView.TranslateX) / inkView.ScaleX, (point.Y - inkView.TranslateY) / inkView.ScaleY);

    private void SetView(double scale, double x, double y)
    {
        inkView.ScaleX = inkView.ScaleY = Math.Clamp(scale, SmallestView, LargestView);
        inkView.TranslateX = x; inkView.TranslateY = y;
        DrawGrid();
        PositionInputBridge();
    }

    // Enlarges or reduces the view around a point of the sheet, which stays where it is.
    private void ZoomAt(Windows.Foundation.Point centre, double factor)
    {
        var to = SheetLayout.Zoom(new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY), centre.X, centre.Y, factor);
        SetView(to.Scale, to.X, to.Y);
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
        double turned = point.Properties.MouseWheelDelta;
        bool command = NativeWindow.IsCommandDown || (e.KeyModifiers & Windows.System.VirtualKeyModifiers.Windows) != 0;
        if (OperatingSystem.IsMacOS() && !command)
        {
            var (across, down) = NativeWindow.ScrollDistance ?? (point.Properties.IsHorizontalMouseWheel ? (turned, 0d) : (0d, turned));
            var to = SheetLayout.Scroll(new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY), across / layout.Scale, down / layout.Scale);
            SetView(to.Scale, to.X, to.Y);
        }
        else ZoomAt(point.Position, Math.Pow(2, turned / 480.0));
        e.Handled = true;
    }

    private void InstallNativeGestures()
    {
        if (XamlRoot is { } surface) NativeGestures.Install(NativeWindow.CalculatorWindowHandle, surface, OnSheetPinched);
    }

    private bool OnSheetPinched(Windows.Foundation.Point inWindow, double magnification)
    {
        if (dialogOpen || sheetFrame?.Visibility != Visibility.Visible || inkSheet is not { XamlRoot: { Content: { } surface } root } sheet || VisualTreeHelper.GetOpenPopupsForXamlRoot(root).Count > 0) return false;
        var at = surface.TransformToVisual(sheet).TransformPoint(inWindow);
        if (at.X < 0 || at.Y < 0 || at.X > sheet.ActualWidth || at.Y > sheet.ActualHeight) return false;
        viewTween.Stop();
        var to = SheetLayout.Pinch(new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY), at.X, at.Y, magnification);
        SetView(to.Scale, to.X, to.Y);
        return true;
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

    private void WakeRecognizer()
    {
        // The model takes about a second to load: begin with the first stroke.
        recognizerLoad ??= Task.Run(() => { var recognizer = new HandwritingRecognizer(); recognizer.Warm(); return recognizer; });
        inkRest.Stop(); inkRest.Start();
    }

    private void RestRecognizer()
    {
        inkRest.Stop();
        if (recognizerLoad is not { } load) return;
        if (inkStrokes.Count > 0 || inkPoints != null) { inkRest.Start(); return; }
        recognizerLoad = null;
        // Several hundred megabytes: released when the hand has rested for a while.
        Task.WhenAll(new Task?[] { readingTask, choosingTask }.OfType<Task>()).ContinueWith(_ => load.ContinueWith(
            task => { if (task.Status == TaskStatus.RanToCompletion) task.Result.Dispose(); }, TaskScheduler.Default), TaskScheduler.Default);
    }

    // The sheet is the paper of the page: the formula stands on it however it was entered.
    private void BuildSheet()
    {
        if (!inkTimersAttached)
        {
            inkTimersAttached = true;
            viewTween.Tick += (_, _) => OnViewTween();
            inkLift.Tick += (_, _) => { inkLift.Stop(); BeginReading(); };
            inkPause.Tick += async (_, _) => { inkPause.Stop(); await FinishReadingAsync(); };
            inkRest.Tick += (_, _) => RestRecognizer();
        }
        inkTouches.Clear(); spentTouches.Clear(); pinch = null; panPointer = null; dragPointer = null; dragAnchor = null; viewTween.Stop();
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
        AutomationProperties.SetName(inkSheet, "纸面");
        inkSheet.PointerPressed += OnInkPressed;
        inkSheet.PointerMoved += OnInkMoved;
        inkSheet.PointerReleased += OnInkReleased;
        inkSheet.PointerCanceled += (sender, e) => { panMenu = false; OnInkReleased(sender, e); };
        inkSheet.PointerCaptureLost += (_, e) =>
        {
            if (inkPointer == e.Pointer.PointerId) EndStroke();
            if (dragPointer == e.Pointer.PointerId) { dragPointer = null; dragAnchor = null; }
            if (panPointer == e.Pointer.PointerId) panPointer = null;
        };
        inkSheet.PointerWheelChanged += OnInkWheel;
        inkSheet.DoubleTapped += (_, e) => { ResetView(); e.Handled = true; };
        inkSheet.ContextRequested += (_, e) => e.Handled = true;
        // The paper that shows grew or shrank, with the window or with the strip under it.
        inkSheet.SizeChanged += (_, _) => { DrawGrid(); RenderSheet(); UpdateCaret(); };
        inkPaper = new Canvas { RenderTransform = inkView, IsHitTestVisible = false };
        inkGrid = PaintedWhereverItLies(new Microsoft.UI.Xaml.Shapes.Path { Stroke = SystemBrush("separatorColor"), Opacity = .45, IsHitTestVisible = false });
        inkPaper.Children.Add(inkGrid);
        inkSheet.Children.Add(inkPaper);
        sheetFrame.Children.Add(inkSheet);
        formulaStage.Children.Add(sheetFrame);
        sheetFormula = null; sheetWelcome = null; shownPlacement = null;
        // Strokes that were on the sheet before the surface was rebuilt.
        inkShapes.Clear();
        foreach (var stroke in inkStrokes) inkPaper.Children.Add(Shape(stroke.Points));
        DrawGrid();
    }

    private static T PaintedWhereverItLies<T>(T shape) where T : Microsoft.UI.Xaml.Shapes.Shape
    {
        shape.MinWidth = shape.MinHeight = 1;
        return shape;
    }

    private Polyline Shape(IEnumerable<InkPoint> points)
    {
        var shape = PaintedWhereverItLies(new Polyline
        {
            Stroke = SystemBrush("labelColor"), StrokeThickness = InkPen, StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false
        });
        foreach (var point in points) shape.Points.Add(new Windows.Foundation.Point(point.X, point.Y));
        // A dot is a stroke too: a line to itself is drawn as a round point.
        if (shape.Points.Count == 1) shape.Points.Add(shape.Points[0]);
        inkShapes.Add(shape);
        return shape;
    }

    private void OnInkPressed(object sender, PointerRoutedEventArgs e)
    {
        if (inkSheet == null || inkPaper == null || dialogOpen || composing) return;
        var point = e.GetCurrentPoint(inkSheet);
        bool mouse = e.Pointer.PointerDeviceType == PointerDeviceType.Mouse, left = point.Properties.IsLeftButtonPressed;
        if (mouse && !left && !point.Properties.IsRightButtonPressed && !point.Properties.IsMiddleButtonPressed) return;
        bool shift = NativeWindow.IsShiftDown || (e.KeyModifiers & Windows.System.VirtualKeyModifiers.Shift) != 0;
        var action = SheetPointer.Begin(mouse, left, shift, HandwritingAvailable);
        if (action == SheetAction.Pan)
        {
            // The right or the middle button drags the paper.
            panPointer = e.Pointer.PointerId; panFrom = point.Position; panX = inkView.TranslateX; panY = inkView.TranslateY;
            panMenu = point.Properties.IsRightButtonPressed;
            inkSheet.CapturePointer(e.Pointer); e.Handled = true;
            return;
        }
        if (e.Pointer.PointerDeviceType == PointerDeviceType.Touch)
        {
            inkTouches[e.Pointer.PointerId] = point.Position;
            if (inkTouches.Count >= 2) { inkSheet.CapturePointer(e.Pointer); dragPointer = null; dragAnchor = null; BeginPinch(); e.Handled = true; return; }
        }
        if (action == SheetAction.Select) { BeginSelection(e, shift); return; }
        if (inkPointer != null) return;
        // The hand is writing again: the paper stays where it is, and what was being read is out of date.
        viewTween.Stop();
        inkLift.Stop(); inkPause.Stop(); inkVersion++; reading?.Cancel(); choosing?.Cancel();
        if (notification != null) { notification = null; UpdateStatus(); }
        if (sheetWelcome != null) sheetWelcome.Visibility = Visibility.Collapsed;
        inkPointer = e.Pointer.PointerId;
        inkPoints = new List<InkPoint> { OnPaper(point.Position) };
        inkShape = Shape(inkPoints);
        inkPaper.Children.Add(inkShape);
        inkSheet.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void BeginSelection(PointerRoutedEventArgs e, bool extend)
    {
        e.Handled = true;
        if (sheetFormula is not { Visibility: Visibility.Visible, Layout: not null } formula || caretMap == null) { ActiveInput.Focus(FocusState.Pointer); return; }
        var point = e.GetCurrentPoint(formula).Position;
        var slot = caretMap.FromGeometry(formula.HitTest(point.X, point.Y));
        if (extend && formulaCaret != null) SelectFormulaRange(selectionAnchor ?? formulaCaret, slot);
        else SelectFormulaCaret(slot);
        dragAnchor = selectionAnchor ?? formulaCaret;
        dragPointer = e.Pointer.PointerId;
        inkSheet!.CapturePointer(e.Pointer);
    }

    private void OnInkMoved(object sender, PointerRoutedEventArgs e)
    {
        if (inkSheet == null) return;
        var position = e.GetCurrentPoint(inkSheet).Position;
        if (panPointer == e.Pointer.PointerId)
        {
            if (!SheetPointer.IsTap((Math.Abs(position.X - panFrom.X) + Math.Abs(position.Y - panFrom.Y)) * layout.Scale)) panMenu = false;
            if (!panMenu) SetView(inkView.ScaleX, panX + position.X - panFrom.X, panY + position.Y - panFrom.Y);
            e.Handled = true; return;
        }
        if (inkTouches.ContainsKey(e.Pointer.PointerId)) inkTouches[e.Pointer.PointerId] = position;
        if (pinch != null) { MovePinch(); e.Handled = true; return; }
        if (dragPointer == e.Pointer.PointerId)
        {
            if (dragAnchor != null && caretMap != null && sheetFormula is { Visibility: Visibility.Visible, Layout: not null } formula)
            {
                var at = e.GetCurrentPoint(formula).Position;
                SelectFormulaRange(dragAnchor, caretMap.FromGeometry(formula.HitTest(at.X, at.Y)));
            }
            e.Handled = true; return;
        }
        if (inkPoints == null || inkShape == null || inkPointer != e.Pointer.PointerId) return;
        var next = OnPaper(position); var last = inkPoints[^1];
        if (Math.Abs(next.X - last.X) + Math.Abs(next.Y - last.Y) < .6 / inkView.ScaleX) return;
        inkPoints.Add(next);
        if (inkPoints.Count == 2) inkShape.Points.RemoveAt(1);
        inkShape.Points.Add(new Windows.Foundation.Point(next.X, next.Y));
        if (recognizerLoad == null && !SheetPointer.IsTap((Math.Abs(next.X - inkPoints[0].X) + Math.Abs(next.Y - inkPoints[0].Y)) * inkView.ScaleX * layout.Scale)) WakeRecognizer();
        e.Handled = true;
    }

    private void OnInkReleased(object sender, PointerRoutedEventArgs e)
    {
        uint id = e.Pointer.PointerId;
        bool panned = panPointer == id, selected = dragPointer == id;
        if (panned) panPointer = null;
        if (selected) { dragPointer = null; dragAnchor = null; }
        inkSheet?.ReleasePointerCapture(e.Pointer);
        if (panned)
        {
            e.Handled = true;
            if (panMenu && inkSheet != null)
                FormulaNavigationMenu().ShowAt(inkSheet, new Microsoft.UI.Xaml.Controls.Primitives.FlyoutShowOptions { Position = e.GetCurrentPoint(inkSheet).Position });
            return;
        }
        inkTouches.Remove(id);
        if (pinch != null && inkTouches.Count < 2) pinch = null;
        // A finger that moved the paper does not write when the other is lifted.
        if (spentTouches.Remove(id) || selected) { e.Handled = true; return; }
        if (inkPointer != id) return;
        EndStroke();
        e.Handled = true;
    }

    private void EndStroke()
    {
        if (inkPoints == null) return;
        var stroke = new InkStroke(inkPoints, InkPen); var shape = inkShape;
        inkPoints = null; inkShape = null; inkPointer = null;
        // A tap is not a decimal point: it puts the caret into the printed formula. Among
        // strokes that are still ink it is a dot of the writing.
        if (SheetPointer.IsTap(stroke.Length * inkView.ScaleX * layout.Scale) && inkStrokes.Count == 0)
        {
            if (shape != null) { inkPaper?.Children.Remove(shape); inkShapes.Remove(shape); }
            PlaceSheetCaret(stroke.Points[0]);
            ShowWelcome();
            return;
        }
        WakeRecognizer();
        inkStrokes.Add(stroke);
        inkLift.Stop(); inkLift.Start(); inkPause.Stop(); inkPause.Start();
    }

    // Puts the caret where the printed formula was tapped, or at its place nearest to the tap.
    private void PlaceSheetCaret(InkPoint point)
    {
        if (sheetFormula is { Visibility: Visibility.Visible, Layout: { } printed } && sheetPlacement is { } place && caretMap != null)
            SelectFormulaCaret(caretMap.FromGeometry(printed.HitTest(point.X - place.X, point.Y - place.Y)));
        ActiveInput.Focus(FocusState.Programmatic);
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
        if (inkStrokes.Count == 0 || inkPoints != null) return false;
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
        if (inkStrokes.Count == 0 || recognizerLoad == null || readingVersion == inkVersion && readingTask != null) return;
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
        if (inkStrokes.Count == 0 || inkPoints != null) return;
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
        if (version != inkVersion || inkSheet == null) return;
        if (!result.Success)
        {
            notification = result.Unwritable ? "纸上已有的算式手写读不了。按 AC 清空，或把它整个划掉，就可以接着写。"
                : "没有认出这个算式。可以接着写、改写，或按 DEL 撤回最后一笔。";
            UpdateStatus();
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
            var work = Task.Run(async () =>
            {
                var recognizer = await load;
                return HandwritingReader.Read(page, strokes, (picture, request) => recognizer.Recognize(picture, request, source.Token), also: 2);
            }, source.Token);
            choosingTask = work;
            others = await work;
        }
        catch (Exception ex) when (ex is OperationCanceledException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException or IOException or InvalidDataException or InvalidOperationException) { return; }
        if (version != inkVersion || workspace.Session.Draft != chosen || !others.Success) return;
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
    private bool RenderSheet()
    {
        if (inkSheet == null || inkPaper == null) return true;
        string source = workspace.Session.Draft;
        double height = WritingHeight();
        ShowWelcome();
        bool formula = false;
        if (source.Length > 0 && height > 0 && ExpressionPreview.IsMathCandidate(source))
            try
            {
                var preview = ExpressionPreview.Create(source, workspace.Session.Mode == CalculationMode.Symbolic);
                string latex = preview.Formula.Latex;
                // A formula that has no place yet came from the keys, or took the place of another:
                // it stands at the left of the paper that shows.
                bool homed = sheetPlacement == null;
                if (sheetPlacement is not { } place)
                {
                    var unit = new FormulaView();
                    unit.SetFormula(latex, SheetBaseSize * HandwritingPlacement.HomeScale, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor());
                    var view = viewTween.IsEnabled ? tweenTo : new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY);
                    if (restView is { } rest && fittedScale is { } fitted && Math.Abs(fitted - view.Scale) < 1e-6)
                    {
                        view = rest; fittedScale = null; restView = null;
                        MoveView(rest);
                    }
                    sheetPlacement = place = HandwritingPlacement.Home(unit.Layout!, SheetBaseSize, view, height, TitleInset);
                }
                var before = sheetFormula?.Layout;
                bool keep = !homed && before != null && pendingMorph == null && sheetPlacement == shownPlacement;
                if (sheetFormula == null)
                {
                    sheetFormula = new FormulaView { IsHitTestVisible = false };
                    sheetFormula.LayoutUpdated += (_, _) => PositionInputBridge();
                    inkPaper.Children.Add(sheetFormula);
                }
                if (sheetFormula.Latex != latex || before == null || pendingMorph != null || sheetPlacement != shownPlacement)
                {
                    sheetFormula.SetFormula(latex, place.FontSize, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor(),
                        animate: pendingMorph == null && !(homed && before != null), morph: pendingMorph, keepLine: keep);
                    if (keep) sheetPlacement = place = HandwritingPlacement.Keep(place, before!, sheetFormula.Layout!);
                    caretMap = null;
                }
                // The origin of the layout lies three units inside the view.
                Canvas.SetLeft(sheetFormula, place.X - 3); Canvas.SetTop(sheetFormula, place.Y - 3);
                shownPlacement = sheetPlacement;
                caretMap ??= new FormulaCaretMap(source, preview.Formula, sheetFormula.Layout!);
                formula = true;
            }
            catch (Exception ex) when (ex is TexParseException or MathException or ArgumentException or InvalidOperationException) { System.Diagnostics.Debug.WriteLine(ex); }
        if (!formula && sheetFormula != null)
        {
            inkPaper.Children.Remove(sheetFormula);
            sheetFormula = null; shownPlacement = null; caretMap = null;
        }
        if (source.Length == 0) sheetPlacement = null;
        RenderStrip();
        return formula || source.Length == 0 || height <= 0;
    }

    private double StripLine()
    {
        if (stripLineType != layout.FormulaScale)
        {
            var unit = new FormulaView();
            unit.SetFormula("= 0", 24 * layout.FormulaScale, SystemColor("labelColor"), SystemColor("controlAccentColor"), SlotColor());
            stripLine = unit.Height; stripLineType = layout.FormulaScale;
        }
        return stripLine;
    }

    private double WritingHeight()
    {
        double frame = sheetFrame is { ActualHeight: > 0 } laid ? laid.ActualHeight : formulaStage.ActualHeight;
        return frame <= 0 || !showPreview || sheetStrip == null ? frame
            : frame - StripLine() - sheetStrip.Padding.Top - sheetStrip.Padding.Bottom - sheetStrip.BorderThickness.Top;
    }

    private void ShowWelcome()
    {
        if (inkSheet == null) return;
        if (sheetWelcome != null) { inkSheet.Children.Remove(sheetWelcome); sheetWelcome = null; }
        if (workspace.Session.Draft.Length > 0 || inkStrokes.Count > 0 || inkPoints != null) return;
        double height = WritingHeight();
        sheetWelcome = new StackPanel { Spacing = 12, IsHitTestVisible = false };
        var prompt = Text("写下一个算式…", 26 * layout.FormulaScale, true);
        prompt.FontWeight = Microsoft.UI.Text.FontWeights.Light;
        prompt.Foreground = SystemBrush("placeholderTextColor");
        sheetWelcome.Children.Add(prompt);
        sheetWelcome.Children.Add(Text(HandwritingAvailable ? "键盘、按键、手写都可以" : "键盘、按键都可以", 12 * layout.ChromeScale, true));
        sheetWelcome.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(sheetWelcome, HandwritingPlacement.HomeLeft);
        Canvas.SetTop(sheetWelcome, Math.Max(0, HandwritingPlacement.HomeLine(SheetBaseSize, height, TitleInset) - sheetWelcome.DesiredSize.Height / 2));
        inkSheet.Children.Insert(0, sheetWelcome);
    }

    // The strip under the paper holds what does not belong to the writing: the value of the
    // formula at its left and, at its right, the other readings; these take a line of their
    // own over a result that leaves them no room. The strip is as tall as what it holds, so
    // nothing lies over the paper and nothing is cut off. A result too tall for it is set
    // smaller, a result too wide is scrolled.
    private void RenderStrip()
    {
        if (sheetStrip == null || sheetFrame == null || sheetFrame.ActualWidth <= 0) return;
        // The other readings belong to the formula as it was read: any other change of it puts them away.
        if (sheetReadingsFor != workspace.Session.Draft) { sheetReadings.Clear(); sheetReadingsFor = null; }
        bool formula = sheetFormula != null;
        double type = layout.FormulaScale, chrome = layout.ChromeScale;
        double available = Math.Max(0, sheetFrame.ActualWidth - sheetStrip.Padding.Left - sheetStrip.Padding.Right);
        // The value while the formula is being written, fainter; the result once it was asked for.
        var value = !formula ? null : workspace.DisplayResult ?? (showPreview ? workspace.Preview : null);
        bool solved = formula && workspace.DisplayResult != null;
        double shown = 0;
        if (SheetFormulaBox() is { } box && sheetPlacement is { } place)
        {
            double scale = viewTween.IsEnabled ? tweenTo.Scale : inkView.ScaleX;
            if (solved && scale <= 1) scale = Math.Min(scale, SheetLayout.Readable(place.FontSize, ReadableType * type));
            shown = box.Height * scale;
        }
        double most = SheetLayout.StripLimit(sheetFrame.ActualHeight, TitleInset, shown, solved) - sheetStrip.Padding.Top - sheetStrip.Padding.Bottom - 2;
        string key = string.Join("|", workspace.Session.Draft, workspace.Session.Mode, value?.Code, solved, showSteps, showPreview, workspace.IsDecimalResult,
            formula, type, chrome, Math.Round(available), string.Join(",", sheetReadings));
        var choices = Choices();
        double choicesWidth = 0, choicesHeight = 0;
        if (choices != null)
        {
            choices.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            choicesWidth = choices.DesiredSize.Width; choicesHeight = choices.DesiredSize.Height;
        }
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
        double size = (solved ? 36 : 24) * type;
        var result = Result(size);
        Button? format = null;
        if (solved && workspace.CanToggleResultFormat)
        {
            string help = workspace.IsDecimalResult ? "显示精确结果" : "显示小数结果";
            format = Button(workspace.IsDecimalResult ? "精确" : "小数", ToggleResultFormat, help);
            format.Content = Text(workspace.IsDecimalResult ? "精确" : "小数", 11 * chrome, true);
            format.Padding = new Thickness(10, 10, 0, 10);
            ToolTipService.SetToolTip(format, help + " · 不重新计算");
            format.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            available = Math.Max(0, available - format.DesiredSize.Width);
        }
        bool beside = choices == null || SheetLayout.Beside(result?.Width ?? 0, choicesWidth, available);
        var notes = solved ? Notes(value!, 12 * chrome, available) : null;
        double notesHeight = 0;
        if (notes != null)
        {
            notes.Measure(new Windows.Foundation.Size(available, double.PositiveInfinity));
            notesHeight = notes.DesiredSize.Height;
        }
        // The strip takes less than half of the sheet while it is written on: the paper is what the sheet is for.
        double limit = Math.Max(StripLine(), most - notesHeight - (beside ? 0 : choicesHeight + 6));
        var steps = solved && showSteps ? Steps(22 * type) : null;
        double stepsHeight = 0;
        if (steps != null)
        {
            steps.Measure(new Windows.Foundation.Size(available, double.PositiveInfinity));
            stepsHeight = steps.DesiredSize.Height + 4;
        }
        if (result != null && SheetLayout.ResultScale(result.Height, limit, stepsHeight) is < 1 and var smaller) result = Result(size * smaller) ?? result;

        ScrollViewer? answer = null;
        var content = new Grid { MinHeight = StripLine() };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int row = 0; row < 4; row++) content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (steps != null)
        {
            double room = SheetLayout.StepsRoom(limit, (result?.Height ?? 0) + 4, StripLine());
            FrameworkElement lines = steps;
            if (steps.DesiredSize.Height > room)
            {
                // The steps that have no room are scrolled: the last of them, which the result follows, shows.
                var scroller = new ScrollViewer
                {
                    Content = steps, MaxHeight = room, HorizontalScrollMode = ScrollMode.Disabled,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
                };
                void ToTheLast() => scroller.ChangeView(null, scroller.ScrollableHeight, null, true);
                scroller.Loaded += (_, _) => ToTheLast();
                scroller.SizeChanged += (_, _) => ToTheLast();
                lines = scroller;
                key += "|" + Math.Round(room);
            }
            lines.Margin = new Thickness(0, 2, 0, 2);
            Grid.SetRow(lines, 1); Grid.SetColumnSpan(lines, 3);
            content.Children.Add(lines);
        }
        if (result != null)
        {
            var scroll = FormulaLine(result);
            scroll.HorizontalAlignment = HorizontalAlignment.Left; scroll.VerticalAlignment = VerticalAlignment.Center; scroll.MaxHeight = limit;
            if (result.Height > limit) { scroll.VerticalScrollMode = ScrollMode.Enabled; scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
            Grid.SetRow(scroll, 2);
            content.Children.Add(scroll);
            if (solved) answer = scroll;
            key += "|" + Math.Round(result.Height) + "|" + Math.Round(Math.Min(result.Height, limit));
        }
        if (format != null)
        {
            format.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetRow(format, 2); Grid.SetColumn(format, 2);
            content.Children.Add(format);
        }
        if (choices != null)
        {
            FrameworkElement row = choicesWidth > available ? FormulaLine(choices) : choices;
            row.VerticalAlignment = VerticalAlignment.Center;
            if (!beside) { Grid.SetColumnSpan(row, 3); row.HorizontalAlignment = HorizontalAlignment.Left; row.Margin = new Thickness(0, 0, 0, 6); }
            else
            {
                Grid.SetRow(row, 2);
                if (result == null) row.HorizontalAlignment = HorizontalAlignment.Left;
                else { Grid.SetColumn(row, 1); row.Margin = new Thickness(SheetLayout.Gap, 0, 0, 0); }
            }
            content.Children.Add(row);
        }
        if (notes != null)
        {
            Grid.SetRow(notes, 3); Grid.SetColumnSpan(notes, 3);
            content.Children.Add(notes);
        }
        key += "|" + beside;
        if (key == stripKey && sheetStrip.Child != null) return;
        stripKey = key;
        resultFormulaScroll = answer;
        sheetStrip.Child = content;
        // With nothing to hold, the strip is not there: the paper has the whole sheet.
        sheetStrip.Visibility = formula && (showPreview || solved) || choices != null ? Visibility.Visible : Visibility.Collapsed;
        if (answer != null) Rise(answer, value!.Code);
    }

    private string? stripKey;
    private double stripLine, stripLineType;

    private StackPanel? Steps(double size)
    {
        if (workspace.Content?.Calculation is not { } calculation || sheetFormula == null) return null;
        var lines = new StackPanel { Spacing = 2 };
        try
        {
            var formatter = new ExpressionTexFormatter();
            string? final = workspace.Result is { } answer ? formatter.Format(answer.Expression, true, true).Latex : null;
            string previous = sheetFormula.Latex;
            foreach (var step in calculation.Steps)
            {
                string latex = formatter.Format(step, true, true).Latex;
                // The shared calculation trace includes the final value.
                // Show it once, in the larger final-result row below.
                if (latex == final || latex == previous) continue;
                previous = latex;
                lines.Children.Add(FormulaLine(NewFormula("= " + latex, size, true)));
                if (lines.Children.Count == 12) break;
            }
        }
        catch (Exception ex) when (ex is TexParseException or ArgumentException or InvalidOperationException) { }
        return lines.Children.Count == 0 ? null : lines;
    }

    private StackPanel? Notes(CalculationValue result, double size, double width)
    {
        var notes = new StackPanel { Spacing = 2 };
        void Add(string text)
        {
            var note = Text(text, size, true);
            note.TextWrapping = TextWrapping.Wrap; note.MaxWidth = width;
            notes.Children.Add(note);
        }
        if (result.Conditions.Count > 0) Add("条件 · " + string.Join("；", result.DisplayConditions));
        if (result.UsesFixedRadians) Add("结果中的三角函数保留原角度含义");
        return notes.Children.Count == 0 ? null : notes;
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
        if (SheetFormulaBox() is not { } box || sheetPlacement is not { } place) return;
        var from = viewTween.IsEnabled ? tweenTo : new SheetView(inkView.ScaleX, inkView.TranslateX, inkView.TranslateY);
        bool fitted = fittedScale is { } scale && Math.Abs(scale - from.Scale) < 1e-6;
        double smallest = SheetLayout.Readable(place.FontSize, ReadableType * layout.FormulaScale);
        var caret = typing ? sheetCaret : null;
        var to = SheetLayout.Reveal(from, inkSheet.ActualWidth, inkSheet.ActualHeight, box, caret, TitleInset, smallest, fitted);
        if (fitted && restView is { } rest && SheetLayout.Reveal(rest, inkSheet.ActualWidth, inkSheet.ActualHeight, box, caret, TitleInset, smallest) == rest) to = rest;
        else if (!fitted && to.Scale < from.Scale - 1e-6) restView = from;
        if (fitted || Math.Abs(to.Scale - from.Scale) > 1e-6) fittedScale = to.Scale < 1 ? to.Scale : null;
        if (fittedScale == null) restView = null;
        MoveView(to);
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
}
