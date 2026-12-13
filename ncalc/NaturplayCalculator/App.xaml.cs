using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.AppLifecycle;
using NaturplayCalculator.Desktop;
using NaturplayCalculator.Input;
using Windows.ApplicationModel.Activation;
using Windows.Graphics;

namespace NaturplayCalculator;

/// <summary>The Windows host of the calculator surface shared with macOS. The window
/// is backed by Windows Acrylic, as the Mac window is by its visual effect view.</summary>
public partial class App : Application
{
    private Window? window;
    private MainView? view;

    public App()
    {
        UnhandledException += (_, e) => Log("errors.log", DateTimeOffset.Now + " " + e.Exception + Environment.NewLine, append: true);
        InitializeComponent();
        AppInstance.GetCurrent().Activated += (_, args) => window?.DispatcherQueue.TryEnqueue(() => Open(args));
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        var main = window = new Window
        {
            Title = "Naturplay Calculator",
            SystemBackdrop = NativeWindow.Backdrop(NativeWindow.IsSystemDark)
        };
        NativeWindow.Attach(main);
        // AppWindow uses physical pixels; size the client area before the first XAML layout.
        double scale = NativeWindow.DisplayScale;
        main.AppWindow.ResizeClient(new SizeInt32((int)(500 * scale), (int)(748 * scale)));
        if (main.AppWindow.Presenter is OverlappedPresenter presenter) NativeWindow.ApplyMinimumSize(presenter);
        var surface = view = new MainView(main);
        main.Content = surface;
        bool saved = false, closing = false;
        main.AppWindow.Closing += async (_, e) =>
        {
            if (saved) return;
            e.Cancel = true;
            if (closing) return;
            closing = true;
            surface.PrepareToClose();
            saved = await surface.SaveAsync();
            closing = false;
            if (saved) { NativeWindow.SetAlwaysOnTop(false); main.Close(); }
        };
        main.Activate();
        surface.DispatcherQueue.TryEnqueue(() => Log("window.log",
            $"Scale={surface.XamlRoot?.RasterizationScale}; Size={main.Bounds}; {NativeWindow.DescribeBackdrop()}; {NativeWindow.DescribeWindowBehavior()}\n", append: false));
        Open(AppInstance.GetCurrent().GetActivatedEventArgs());
    }

    // An ncalc: link names an expression to calculate, at launch or in a running window.
    private void Open(AppActivationArguments args)
    {
        NativeWindow.Activate();
        if (args.Data is not IProtocolActivatedEventArgs link || view == null) return;
        try { if (ActivationInput.Parse(link.Uri) is { } expression) view.OpenExpression(expression); }
        catch (FormatException error) { Log("errors.log", DateTimeOffset.Now + " Activation: " + error.Message + Environment.NewLine, append: true); }
    }

    private static void Log(string name, string text, bool append)
    {
        try
        {
            Directory.CreateDirectory(NativeWindow.LogDirectory);
            string path = Path.Combine(NativeWindow.LogDirectory, name);
            if (append) File.AppendAllText(path, text); else File.WriteAllText(path, text);
        }
        catch (Exception failure) when (failure is IOException || failure is UnauthorizedAccessException) { }
    }
}
