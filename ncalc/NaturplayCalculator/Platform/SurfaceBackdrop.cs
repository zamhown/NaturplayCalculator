using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace NaturplayCalculator.Desktop;

/// <summary>
/// Thin Windows Acrylic that lets the desktop show through like the Mac's visual effect
/// view. The default desktop Acrylic is dense and turns solid whenever another window is
/// active, which leaves the light keypad on a flat gray; this one stays frosted. A
/// high-contrast theme still replaces the material with a solid color. The surface
/// creates a new backdrop for every appearance, so the theme is fixed per instance.
/// </summary>
internal sealed partial class SurfaceBackdrop : SystemBackdrop
{
    private readonly bool dark;
    private DesktopAcrylicController? controller;

    public SurfaceBackdrop(bool dark) => this.dark = dark;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot root)
    {
        base.OnTargetConnected(target, root);
        if (!DesktopAcrylicController.IsSupported()) return;
        controller = new DesktopAcrylicController
        {
            Kind = DesktopAcrylicKind.Thin,
            TintColor = dark ? Windows.UI.Color.FromArgb(255, 32, 32, 32) : Windows.UI.Color.FromArgb(255, 243, 243, 243),
            TintOpacity = dark ? .25f : .2f,
            LuminosityOpacity = dark ? .62f : .68f,
            FallbackColor = NativeWindow.ResolveSystemColor("windowBackgroundColor", dark ? ElementTheme.Dark : ElementTheme.Light)
        };
        controller.SetSystemBackdropConfiguration(new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = dark ? SystemBackdropTheme.Dark : SystemBackdropTheme.Light,
            IsHighContrast = new AccessibilitySettings().HighContrast
        });
        controller.AddSystemBackdropTarget(target);
    }

    // This backdrop keeps its own configuration. The base implementation expects the
    // default configuration it tracks and throws for this target when the theme changes.
    protected override void OnDefaultSystemBackdropConfigurationChanged(ICompositionSupportsSystemBackdrop target, XamlRoot root) { }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        controller?.RemoveSystemBackdropTarget(target);
        controller?.Dispose();
        controller = null;
        base.OnTargetDisconnected(target);
    }
}
