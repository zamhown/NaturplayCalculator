using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Model;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Layout;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    private Border numericUnderline = null!, symbolicUnderline = null!;
    private Button steps = null!, pin = null!;
    private Grid page = null!, tools = null!, navigationHost = null!;
    private Canvas surface = null!, keyLayer = null!;
    private RowDefinition? toolbarRow;
    private ColumnDefinition? pinColumn;
    private Border strip = null!, panel = null!;
    private Canvas cardLayer = null!;
    private readonly List<Border> cards = new();
    // Cards and the caps inside them share one centre: a cap is inset by KeyCapInset.
    private const double CardRadius = 14;
    private Button? menuButton;
    private Button? scopeAction;
    private EditorSymbol? parentScopeSymbol;
    private SurfaceLayout layout = SurfaceLayout.Compute(0, 0);
    private double renderedFormulaScale = 1, renderedChromeScale = 1;
    private Button? equalsKey;
    private readonly List<(KeySlot Slot, Button Key)> placedKeys = new();
    private readonly Dictionary<Button, double> keyTypeSizes = new();
    private readonly Dictionary<Button, (ScientificKey Key, FormulaView Face, double Size)> mathKeys = new();
    private readonly Dictionary<FormulaView, double> renderedFaceSizes = new();
    private TextBlock Caption(string label) => Text(label, 11, true);
    private bool SlimLayout => layout.Posture == SurfacePosture.Slim;

    private void BuildSurface(bool restoreFocus = true)
    {
        updating = true;
        keyTypeSizes.Clear();
        mathKeys.Clear();
        placedKeys.Clear();
        formulaEdit = null;
        layout = SurfaceLayout.Compute(ActualWidth, ActualHeight, symbolic: SymbolicKeys);
        RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        window.SystemBackdrop = acrylic ? NativeWindow.Backdrop(dark) : null;
        NativeWindow.SetAppearance(theme);
        UpdateSystemPalette();
        root = new Grid { Background = acrylic ? TransparentBrush() : SystemBrush("windowBackgroundColor") };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SurfaceLayout.TitleBarHeight) });
        root.RowDefinitions.Add(new RowDefinition());
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(pinColumn = new ColumnDefinition { Width = new GridLength(40 + NativeWindow.CaptionInset) });
        var titlebar = new Grid { Background = TransparentBrush() };
        header.Children.Add(titlebar); root.Children.Add(header);
        // The page reaches up under the title bar and shows through it; the title bar lies over it,
        // so that the window is still dragged there and its buttons are still pressed.
        Canvas.SetZIndex(header, 1);
        window.ExtendsContentIntoTitleBar = true; window.SetTitleBar(titlebar);
        // Keep the control outside the registered drag region, at native size.
        pin = Icon("\uE718", OnWindows("置顶到所有桌面与全屏空间", "画中画"), ToggleAlwaysOnTop);
        pin.Width = pin.Height = 24; pin.Padding = new Thickness(0);
        pin.HorizontalAlignment = HorizontalAlignment.Right; pin.Margin = new Thickness(0, 0, 8 + NativeWindow.CaptionInset, 0);
        Grid.SetColumn(pin, 1); header.Children.Add(pin);
        header.Loaded += (_, _) => UpdateTitlebarHitRegions();
        header.SizeChanged += (_, _) => UpdateTitlebarHitRegions();
        // One design surface below the native title strip scales with the window.
        // Every rectangle on it comes from SurfaceLayout, so the page, navigation
        // and keys share one geometry and can be verified without a window.
        surface = new Canvas();
        var scaler = new Viewbox { Child = surface, Stretch = Stretch.Uniform };
        Grid.SetRow(scaler, 1); root.Children.Add(scaler);
        page = new Grid();
        page.RowDefinitions.Add(new RowDefinition());
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        toolbarRow = new RowDefinition { Height = new GridLength(layout.ToolbarHeight) };
        page.RowDefinitions.Add(toolbarRow);
        surface.Children.Add(page);
        formulas = new StackPanel { Spacing = 14, Margin = new Thickness(20, 18, 20, 14), VerticalAlignment = VerticalAlignment.Center };
        formulaScroll = new ScrollViewer
        {
            Content = formulas, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center
        };
        var displayScroll = formulaScroll;
        formulas.SizeChanged += (_, _) =>
        {
            if (workspace.Result != null) displayScroll.ChangeView(null, displayScroll.ScrollableHeight, null, true);
            else EnsureFormulaCaretVisible();
        };
        displayScroll.SizeChanged += (_, _) => EnsureFormulaCaretVisible();
        BuildFormulaEditor(page);
        // Errors and completion messages appear only when needed, inside the
        // calculation display. There is no permanent status bar.
        status = Text("", 11, true); status.TextWrapping = TextWrapping.Wrap;
        status.Margin = new Thickness(16, 0, 16, 6); status.Visibility = Visibility.Collapsed;
        var errorRow = new Grid();
        errorRow.ColumnDefinitions.Add(new ColumnDefinition());
        errorRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        errorRow.Children.Add(status);
        locateErrorButton = Button("定位", LocateError, "定位算式中的错误");
        locateErrorButton.Visibility = Visibility.Collapsed; locateErrorButton.Margin = new Thickness(0, 0, 12, 0);
        Grid.SetColumn(locateErrorButton, 1); errorRow.Children.Add(locateErrorButton);
        Grid.SetRow(errorRow, 1); page.Children.Add(errorRow);
        // The toolbar is designed at native size and scaled as one piece, so its
        // labels and targets never shrink below native size in a small window.
        tools = new Grid { Height = 38, Margin = new Thickness(8, 0, 8, 0) };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition());
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var modes = Row(2);
        menuButton = Button("", () => { }, "外观、文件与使用说明");
        menuButton.Content = menuSymbol = new EditorSymbol(EditorSymbolKind.Menu, SystemBrush("labelColor"));
        menuButton.Padding = new Thickness(0); menuButton.Width = 32; menuButton.Height = 32;
        menuButton.Flyout = SettingsMenu(); modes.Children.Add(menuButton);
        numeric = ModeTab("数值", CalculationMode.Numeric, out numericUnderline);
        symbolic = ModeTab("符号", CalculationMode.Symbolic, out symbolicUnderline);
        modes.Children.Add(numeric); modes.Children.Add(symbolic); tools.Children.Add(modes);
        scopeAction = Button("", MoveToParentScopeAfter, Keys("退出当前结构  ⌥→"));
        scopeAction.Content = parentScopeSymbol = new EditorSymbol(EditorSymbolKind.ParentScope, SystemBrush("secondaryLabelColor"));
        scopeAction.Padding = new Thickness(0); scopeAction.Width = 36; scopeAction.Visibility = Visibility.Collapsed;
        parentScopeSymbol.Width = parentScopeSymbol.Height = 20;
        modes.Children.Add(scopeAction);
        var context = Row(0); context.HorizontalAlignment = HorizontalAlignment.Right;
        // Handwriting is a way of entering, like the two ways of calculating beside it: a word, not an icon.
        handwritingButton = Button("手写", ToggleHandwriting, "手写输入：在纸面上用手指、笔或鼠标写算式");
        handwritingButton.Content = Caption("手写"); handwritingButton.Padding = new Thickness(8, 6, 8, 6);
        handwritingButton.Margin = new Thickness(6, 0, 0, 0);
        handwritingButton.Visibility = HandwritingAvailable ? Visibility.Visible : Visibility.Collapsed;
        modes.Children.Add(handwritingButton);
        angle = Button("RAD", () => { workspace.SetRadians(!workspace.Session.DraftUseRadians); Refresh(); QueueSave(); });
        angle.Padding = new Thickness(6, 6, 6, 6); context.Children.Add(angle);
        steps = Button("过程", () => { showSteps = !showSteps; UpdateModeButtons(); RenderFormulas(); SavePreferences(); }, "显示或隐藏计算过程");
        steps.Visibility = SlimLayout ? Visibility.Collapsed : Visibility.Visible;
        steps.Content = Caption("过程"); steps.Padding = new Thickness(7, 6, 7, 6); context.Children.Add(steps);
        context.Children.Add(Icon("\uE81C", "历史记录", () => _ = ToggleHistoryAsync()));
        if (!SlimLayout) context.Children.Add(Icon("\uE8C8", Keys("复制结果  ⌘⇧C"), CopyResult));
        Grid.SetColumn(context, 2); tools.Children.Add(context);
        var toolbar = new Viewbox { Child = tools, Stretch = Stretch.Uniform };
        Grid.SetRow(toolbar, 2); page.Children.Add(toolbar);

        // The instrument is opaque: a strip under the toolbar and a panel under the keys.
        // Only the paper shows the glass, so the two read as separate surfaces. Both lie
        // beneath the page, whose toolbar is drawn on the strip.
        foreach (var plate in new[] { strip = new Border(), panel = new Border() })
        {
            plate.Background = new SolidColorBrush(SystemColor("windowBackgroundColor")) { Opacity = acrylic ? .92 : 1 };
            plate.BorderBrush = SystemBrush("separatorColor"); plate.IsHitTestVisible = false;
            surface.Children.Insert(0, plate);
        }
        cards.Clear();
        cardLayer = new Canvas { IsHitTestVisible = false }; surface.Children.Add(cardLayer);
        navigationHost = new Grid(); surface.Children.Add(navigationHost);
        keyLayer = new Canvas(); surface.Children.Add(keyLayer);
        keyLayer.PointerExited += (_, _) => HideGlider();
        BuildKeyboard();
        UpdateSurfaceSize(layout);
        Content = root; updating = false;
        if (loaded && restoreFocus) DispatcherQueue.TryEnqueue(() => input.Focus(FocusState.Programmatic));
    }

    // A resize inside one posture moves the existing controls. The posture itself
    // changes only through RebuildSurfacePreservingInput, never mid-composition.
    private void UpdateSurfaceSize() => UpdateSurfaceSize(SurfaceLayout.Compute(ActualWidth, ActualHeight, layout.Posture, SymbolicKeys));

    // Symbolic calculation offers the unknown x beside the constants.
    private bool SymbolicKeys => workspace.Session.Mode == CalculationMode.Symbolic;

    /// <summary>The height of the title bar in the units of the design surface.</summary>
    private double TitleInset => SurfaceLayout.TitleBarHeight / layout.Scale;

    private void UpdateSurfaceSize(SurfaceLayout next)
    {
        bool sameKeys = next.HasSameKeys(layout);
        layout = next;
        surface.Width = layout.Width; surface.Height = layout.Height;
        NativeWindow.Rasterize(surface, (XamlRoot?.RasterizationScale ?? 1) * layout.Scale);
        // The paper is one surface to the top of the window: the page takes the strip of the title
        // bar as well. What is read and pressed on it keeps clear of that strip.
        Place(page, new LayoutRect(layout.Page.X, layout.Page.Y - TitleInset, layout.Page.Width, layout.Page.Height + TitleInset));
        if (formulaScroll != null) formulaScroll.Margin = new Thickness(0, TitleInset, 0, 0);
        if (toolbarRow != null) toolbarRow.Height = new GridLength(layout.ToolbarHeight);
        tools.Width = Math.Max(0, layout.Page.Width / layout.ToolbarScale - 16);
        Place(navigationHost, layout.Navigation);
        PlaceInstrument();
        if (sameKeys) { PlaceKeys(); UpdateKeyTypography(); UpdateEditorToolSizes(); }
        else BuildKeyboard();
        UpdateStatus();
        UpdateTitlebarHitRegions();
        // Formula type follows the page; redraw only for a visible change. A
        // rebuild in progress (updating) renders again through Refresh.
        if (loaded && !composing && !updating && (Changed(layout.FormulaScale, renderedFormulaScale) || Changed(layout.ChromeScale, renderedChromeScale)))
            RenderFormulas();

        static bool Changed(double value, double rendered) => Math.Abs(value - rendered) > rendered * .03;
    }

    // One device pixel, in design units.
    private double Hairline => 1 / Math.Max(.01, (XamlRoot?.RasterizationScale ?? 1) * layout.Scale);

    // The strip runs under the toolbar at the foot of the page; the panel fills the rest
    // below it, or stands beside the page in landscape. A hairline marks where the
    // instrument meets the paper.
    private void PlaceInstrument()
    {
        double left = layout.Navigation.X;
        foreach (var slot in layout.Keys) left = Math.Min(left, slot.Bounds.X);
        bool beside = left >= layout.Page.Right - 1;
        double edge = beside ? Math.Max(0, left - SurfaceLayout.ZoneGap) : layout.Width;
        strip.BorderThickness = new Thickness(0, Hairline, 0, 0);
        Place(strip, new LayoutRect(0, layout.Page.Bottom - layout.ToolbarHeight, edge, layout.ToolbarHeight));
        panel.BorderThickness = beside ? new Thickness(Hairline, 0, 0, 0) : new Thickness(0);
        Place(panel, beside ? new LayoutRect(edge, 0, layout.Width - edge, layout.Height)
            : new LayoutRect(0, layout.Page.Bottom, layout.Width, layout.Height - layout.Page.Bottom));
    }

    // Numbers stand out, operators sit a step back and functions rest closest to the
    // panel: three tones part the blocks without a border around any key.
    private Brush CardFill(KeyTone tone) => tone switch
    {
        KeyTone.Number => dark ? Wash("labelColor", .15) : Wash("controlColor", .8),
        KeyTone.Operator => Wash("labelColor", dark ? .09 : .075),
        _ => Wash("labelColor", dark ? .05 : .04)
    };

    private void PlaceCards()
    {
        while (cards.Count < layout.Cards.Count)
        {
            var added = new Border();
            cards.Add(added); cardLayer.Children.Add(added);
        }
        for (int i = 0; i < cards.Count; i++)
        {
            var card = cards[i];
            card.Visibility = i < layout.Cards.Count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= layout.Cards.Count) continue;
            card.Background = CardFill(layout.Cards[i].Tone);
            card.BorderBrush = SystemBrush("separatorColor"); card.BorderThickness = new Thickness(Hairline);
            card.CornerRadius = new CornerRadius(CardRadius);
            Place(card, layout.Cards[i].Bounds);
        }
    }

    private void Place(FrameworkElement element, LayoutRect bounds)
    {
        // Layout rounding snaps each element's offset and size separately; snap
        // the shared edges first so neighbouring cells meet instead of overlapping.
        var cell = bounds.Snap(XamlRoot?.RasterizationScale ?? 1);
        Canvas.SetLeft(element, cell.X); Canvas.SetTop(element, cell.Y);
        element.Width = cell.Width; element.Height = cell.Height;
    }

    private void UpdateTitlebarHitRegions()
    {
        if (XamlRoot == null || ActualWidth <= 0) return;
        // The title-bar presenter reserves the native caption strip as a
        // non-client region. Explicit passthrough keeps this control clickable.
        // Windows draws its caption buttons at the right; the pin sits beside them.
        double scale = XamlRoot.RasterizationScale, inset = NativeWindow.CaptionInset;
        if (pinColumn != null) pinColumn.Width = new GridLength(40 + inset);
        pin.Margin = new Thickness(0, 0, 8 + inset, 0);
        InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id).SetRegionRects(
            NonClientRegionKind.Passthrough,
            new[] { new Windows.Graphics.RectInt32((int)Math.Floor(Math.Max(0, ActualWidth - 40 - inset) * scale),
                0, (int)Math.Ceiling(40 * scale), (int)Math.Ceiling(32 * scale)) });
    }

    private Button ModeTab(string label, CalculationMode mode, out Border underline)
    {
        underline = new Border { CornerRadius = new CornerRadius(10), Background = SystemBrush("secondarySystemFillColor") };
        var content = new Grid { Height = 27, MinWidth = 39 };
        content.Children.Add(underline);
        var labelText = Text(label, 11); labelText.HorizontalAlignment = HorizontalAlignment.Center;
        content.Children.Add(labelText);
        var button = Button(label, () => ChangeMode(mode));
        button.Content = content; button.Padding = new Thickness(0); button.CornerRadius = new CornerRadius(10);
        return button;
    }

    private static ScrollViewer FormulaLine(UIElement content) => new()
    {
        Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollMode = ScrollMode.Enabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
        VerticalScrollMode = ScrollMode.Disabled
    };

    private TextBox SourceInput(string placeholder)
    {
        var field = new ExpressionTextBox
        {
            PlaceholderText = placeholder, FontFamily = new FontFamily(NativeWindow.InterfaceFont), FontSize = 15,
            FontWeight = FontWeights.Normal, Padding = new Thickness(10, 6, 8, 6),
            CornerRadius = new CornerRadius(0), Background = TransparentBrush(),
            Foreground = SystemBrush("textColor"), BorderThickness = new Thickness(0),
            SelectionHighlightColor = SystemBrush("selectedTextBackgroundColor"), IsSpellCheckEnabled = false,
            MaxLength = 256 * 1024, VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, MinHeight = 36
        };
        foreach (var key in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused",
            "TextControlBorderBrush", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" }) field.Resources[key] = TransparentBrush();
        field.Resources["TextControlForegroundFocused"] = SystemBrush("textColor");
        field.Resources["TextControlPlaceholderForeground"] = SystemBrush("placeholderTextColor");
        field.Resources["TextControlPlaceholderForegroundFocused"] = SystemBrush("placeholderTextColor");
        field.Resources["TextControlPlaceholderForegroundPointerOver"] = SystemBrush("placeholderTextColor");
        return field;
    }

    private void MoveInputCaret(int direction)
    {
        NavigateFormula(direction < 0 ? Windows.System.VirtualKey.Left : Windows.System.VirtualKey.Right);
    }
}
