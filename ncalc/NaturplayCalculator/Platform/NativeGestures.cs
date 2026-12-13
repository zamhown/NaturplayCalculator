using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace NaturplayCalculator.Desktop;

internal static class NativeGestures
{
    public static bool IsInstalled => false;
    public static bool Install(nint calculatorWindow, XamlRoot surface, Func<Point, double, bool> pinched) => false;
    public static void Remove() { }
}
