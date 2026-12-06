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
        window.SystemBackdrop = acrylic ? new DesktopAcrylicBackdrop() : null;
        MacWindowIntegration.SetAppearance(theme);
        UpdateSystemPalette();
        root = new Grid { Background = acrylic ? TransparentBrush() : SystemBrush("windowBackgroundColor") };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(SurfaceLayout.TitleBarHeight) });
        root.RowDefinitions.Add(new RowDefinition());
        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        var titlebar = new Grid { Background = TransparentBrush() };
        header.Children.Add(titlebar); root.Children.Add(header);
        window.ExtendsContentIntoTitleBar = true; window.SetTitleBar(titlebar);
        // Keep the control outside the registered drag region, at native size.
        pin = Icon("\uE718", "置顶到所有桌面与全屏空间", ToggleAlwaysOnTop);
        pin.Width = pin.Height = 24; pin.Padding = new Thickness(0);
        pin.HorizontalAlignment = HorizontalAlignment.Right; pin.Margin = new Thickness(0, 0, 8, 0);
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
        tapeRows.Clear();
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
        scopeAction = Button("", MoveToParentScopeAfter, "退出当前结构  ⌥→");
        scopeAction.Content = parentScopeSymbol = new EditorSymbol(EditorSymbolKind.ParentScope, SystemBrush("secondaryLabelColor"));
        scopeAction.Padding = new Thickness(0); scopeAction.Width = 36; scopeAction.Visibility = Visibility.Collapsed;
        parentScopeSymbol.Width = parentScopeSymbol.Height = 20;
        modes.Children.Add(scopeAction);
        var context = Row(0); context.HorizontalAlignment = HorizontalAlignment.Right;
        angle = Button("RAD", () => { workspace.SetRadians(!workspace.Session.DraftUseRadians); Refresh(); QueueSave(); });
        angle.Padding = new Thickness(6, 6, 6, 6); context.Children.Add(angle);
        steps = Button("过程", () => { showSteps = !showSteps; UpdateModeButtons(); RenderFormulas(); }, "显示或隐藏计算过程");
        steps.Visibility = SlimLayout ? Visibility.Collapsed : Visibility.Visible;
        steps.Content = Caption("过程"); steps.Padding = new Thickness(7, 6, 7, 6); context.Children.Add(steps);
        context.Children.Add(Icon("\uE81C", "历史记录", () => _ = ToggleHistoryAsync()));
        if (!SlimLayout) context.Children.Add(Icon("\uE8C8", "复制结果  ⌘⇧C", CopyResult));
        Grid.SetColumn(context, 2); tools.Children.Add(context);
        var toolbar = new Viewbox { Child = tools, Stretch = Stretch.Uniform };
        Grid.SetRow(toolbar, 2); page.Children.Add(toolbar);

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

    private void UpdateSurfaceSize(SurfaceLayout next)
    {
        bool sameKeys = next.HasSameKeys(layout);
        layout = next;
        surface.Width = layout.Width; surface.Height = layout.Height;
        Place(page, layout.Page);
        if (toolbarRow != null) toolbarRow.Height = new GridLength(layout.ToolbarHeight);
        tools.Width = Math.Max(0, layout.Page.Width / layout.ToolbarScale - 16);
        Place(navigationHost, layout.Navigation);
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
        // Uno's title-bar presenter reserves the native caption strip as a
        // non-client region. Explicit passthrough keeps this control clickable.
        double scale = XamlRoot.RasterizationScale;
        InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id).SetRegionRects(
            NonClientRegionKind.Passthrough,
            new[] { new Windows.Graphics.RectInt32((int)Math.Floor(Math.Max(0, ActualWidth - 40) * scale),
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
            PlaceholderText = placeholder, FontFamily = new FontFamily("Helvetica Neue"), FontSize = 15,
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
