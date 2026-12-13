using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using NaturplayCalculator.History;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Animation;
using Windows.Storage;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.ViewManagement;

namespace NaturplayCalculator.Desktop;

/// <summary>
/// Small Windows boundary, the counterpart of the AppKit one. WinUI owns the window,
/// its title bar and its Acrylic backdrop; the surface's AppKit color roles are
/// resolved by <see cref="SystemPalette"/> from the Windows theme and accent.
/// </summary>
internal static partial class NativeWindow
{
    private static Window? window;
    private static Windows.Graphics.SizeInt32? restoreSize;
    private static readonly UISettings Settings = new();
    private static readonly AccessibilitySettings Accessibility = new();

    /// <summary>Interface text: Segoe UI Variable where Windows ships it, Segoe UI before that.</summary>
    public static string InterfaceFont { get; } =
        File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "SegUIVar.ttf")) ? "Segoe UI Variable Text" : "Segoe UI";
    /// <summary>The face that draws symbols the interface font lacks.</summary>
    public const string SymbolFont = "Segoe UI Symbol";

    public static void Attach(Window value) => window = value;
    internal static nint CalculatorWindowHandle => window == null ? 0 : WinRT.Interop.WindowNative.GetWindowHandle(window);
    /// <summary>Physical pixels per logical pixel on the window's display.</summary>
    public static double DisplayScale => CalculatorWindowHandle is var handle and not 0 ? Math.Max(1, GetDpiForWindow(handle) / 96.0) : 1;

    public static bool IsAlwaysOnTop => window?.AppWindow.Presenter.Kind == AppWindowPresenterKind.CompactOverlay;
    public static bool IsSystemDark => Settings.GetColorValue(UIColorType.Background).R < 128;
    public static bool IsCommandDown => Down(VirtualKey.Control);
    public static bool IsShiftDown => Down(VirtualKey.Shift);
    public static bool IsOptionDown => Down(VirtualKey.Menu);
    public static (double Across, double Down)? ScrollDistance => null;
    /// <summary>WinUI reports virtual keys; <see cref="NativeKeyboard"/> resolves the layout's characters.</summary>
    public static string CurrentKeyText => "";
    private static bool Down(VirtualKey key) => (InputKeyboardSource.GetKeyStateForCurrentThread(key) & CoreVirtualKeyStates.Down) != 0;

    /// <summary>Session and appearance files: the package's local folder, as earlier Windows releases used.</summary>
    public static string DataDirectory => PackageFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Naturplay Calculator");
    /// <summary>Window and error diagnostics. They are never shown in the interface.</summary>
    public static string LogDirectory => Path.Combine(DataDirectory, "Logs");
    private static string? PackageFolder
    {
        get
        {
            try { return ApplicationData.Current.LocalFolder.Path; }
            catch (Exception error) when (error is InvalidOperationException or COMException) { return null; }
        }
    }

    /// <summary>Logical width of the caption buttons at the right of the title strip.</summary>
    public static double CaptionInset => window?.AppWindow.TitleBar is { } bar && window.Content?.XamlRoot is { RasterizationScale: > 0 } root
        ? bar.RightInset / root.RasterizationScale : 138;

    /// <summary>Desktop file pickers need their owner window.</summary>
    public static void PreparePicker(object picker) => WinRT.Interop.InitializeWithWindow.Initialize(picker, CalculatorWindowHandle);

    public static void Activate() => window?.Activate();

    /// <summary>An application style by key. Native AOT may return the resource as a plain
    /// WinRT object, so ask it for the Style interface rather than casting the wrapper.</summary>
    public static Style Style(string key) => WinRT.CastExtensions.As<Style>(Application.Current.Resources[key]);

    /// <summary>The window material: thin Acrylic that stays frosted while inactive.</summary>
    public static Microsoft.UI.Xaml.Media.SystemBackdrop Backdrop(bool dark) => new SurfaceBackdrop(dark);
    /// <summary>The surface is scaled as a whole; rasterize text and strokes at the final
    /// device scale instead of resampling them, which leaves every glyph soft.</summary>
    public static void Rasterize(UIElement element, double scale) { if (scale > 0) element.RasterizationScale = scale; }


    /// <summary>Windows keeps a window above all others as picture-in-picture: the
    /// compact overlay presenter. Unpinning restores the normal, resizable window.</summary>
    public static bool SetAlwaysOnTop(bool enabled)
    {
        if (window == null) return false;
        try
        {
            if (enabled)
            {
                var overlay = CompactOverlayPresenter.Create();
                overlay.InitialSize = CompactOverlaySize.Large;
                if (window.AppWindow.Presenter.Kind != AppWindowPresenterKind.CompactOverlay) restoreSize = window.AppWindow.Size;
                window.AppWindow.SetPresenter(overlay);
                // A portrait calculator, not the presenter's landscape video default; Windows clamps it to the overlay limits.
                window.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(340 * DisplayScale), (int)(520 * DisplayScale)));
            }
            else if (window.AppWindow.Presenter.Kind != AppWindowPresenterKind.Overlapped)
            {
                var overlapped = OverlappedPresenter.Create();
                ApplyMinimumSize(overlapped);
                window.AppWindow.SetPresenter(overlapped);
                if (restoreSize is { } size) window.AppWindow.Resize(size);
                restoreSize = null;
            }
            return true;
        }
        catch (Exception error) when (error is COMException or ArgumentException) { return false; }
    }

    /// <summary>The smallest window the surface lays out for, in physical pixels.</summary>
    public static void ApplyMinimumSize(OverlappedPresenter presenter)
    {
        presenter.PreferredMinimumWidth = (int)Math.Ceiling(300 * DisplayScale);
        presenter.PreferredMinimumHeight = (int)Math.Ceiling(360 * DisplayScale);
    }

    public static string DescribeWindowBehavior() => window == null ? "No window" :
        $"Pinned={IsAlwaysOnTop}; Presenter={window.AppWindow.Presenter.Kind}; Visible={window.AppWindow.IsVisible}; " +
        $"Client={window.AppWindow.ClientSize.Width}x{window.AppWindow.ClientSize.Height}; CaptionInset={CaptionInset:0.#}";

    public static string DescribeBackdrop() => window == null ? "No window" :
        $"Backdrop={window.SystemBackdrop?.GetType().Name ?? "none"}; AcrylicSupported={DesktopAcrylicController.IsSupported()}; " +
        $"TransparencyEffects={Settings.AdvancedEffectsEnabled}; HighContrast={Accessibility.HighContrast}; Dark={IsSystemDark}";

    /// <summary>The caption buttons are drawn by the system title bar; give them the surface's ink.</summary>
    public static void SetAppearance(ElementTheme theme)
    {
        if (window?.AppWindow.TitleBar is not { } bar) return;
        bar.ButtonBackgroundColor = bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = bar.ButtonHoverForegroundColor = bar.ButtonPressedForegroundColor = Opaque(ResolveSystemColor("labelColor", theme));
        bar.ButtonInactiveForegroundColor = Opaque(ResolveSystemColor("secondaryLabelColor", theme));
        bar.ButtonHoverBackgroundColor = ResolveSystemColor("secondarySystemFillColor", theme);
        bar.ButtonPressedBackgroundColor = ResolveSystemColor("systemFillColor", theme);
    }

    public static Color ResolveSystemColor(string selector, ElementTheme theme)
    {
        bool dark = theme == ElementTheme.Dark || theme == ElementTheme.Default && IsSystemDark;
        var color = SystemPalette.Resolve(selector, dark, Accent(), Accessibility.HighContrast ? Contrast() : null);
        return Color.FromArgb(color.A, color.R, color.G, color.B);
    }

    public static string AppearanceFingerprint(ElementTheme theme)
    {
        // Theme names alone miss accent and contrast changes within one scheme.
        static string Hex(Color c) => $"{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
        return $"Dark={IsSystemDark}|Theme={theme}|HighContrast={Accessibility.HighContrast}:{Accessibility.HighContrastScheme}" +
            $"|Transparency={Settings.AdvancedEffectsEnabled}|Accent={Hex(Settings.GetColorValue(UIColorType.Accent))}" +
            $"|Label={Hex(ResolveSystemColor("labelColor", theme))}|Window={Hex(ResolveSystemColor("windowBackgroundColor", theme))}";
    }

    /// <summary>The first Windows releases kept the draft and history in application settings.</summary>
    public static CalculatorSession? LegacySession()
    {
        try
        {
            var stored = ApplicationData.Current.LocalSettings.Values;
            var values = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (string key in new[] { "laststr", "hudu", "calculationMode", "htyn" })
                if (stored.TryGetValue(key, out var value)) values[key] = value;
            if (values.TryGetValue("htyn", out var total) && total is int count)
                for (int i = Math.Max(0, count - CalculatorSession.MaxHistory); i < count; i++)
                    if (stored.TryGetValue("hty" + i, out var entry)) values["hty" + i] = entry;
            return LegacySettingsSession.Read(values);
        }
        catch (Exception error) when (error is InvalidOperationException or COMException) { return null; }
    }

    private static AccentShades Accent() => new(Paint(Settings.GetColorValue(UIColorType.Accent)),
        Paint(Settings.GetColorValue(UIColorType.AccentDark1)), Paint(Settings.GetColorValue(UIColorType.AccentLight2)));

#pragma warning disable CS0618 // UIElementColor remains the documented source of high-contrast theme colors.
    private static ContrastColors Contrast() => new(Element(UIElementType.Window), Element(UIElementType.WindowText),
        Element(UIElementType.Highlight), Element(UIElementType.HighlightText), Element(UIElementType.GrayText),
        Element(UIElementType.ButtonFace), Element(UIElementType.Hotlight));
    private static PaintColor Element(UIElementType type) => Paint(Settings.UIElementColor(type));
#pragma warning restore CS0618

    private static PaintColor Paint(Color color) => new(color.A, color.R, color.G, color.B);
    private static Color Opaque(Color color) => Color.FromArgb(255, color.R, color.G, color.B);

    [LibraryImport("user32.dll")]
    private static partial uint GetDpiForWindow(nint window);
}
