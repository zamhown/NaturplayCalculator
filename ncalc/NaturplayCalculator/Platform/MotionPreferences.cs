using Windows.UI.ViewManagement;

namespace NaturplayCalculator.Desktop;

/// <summary>Reads the live Windows preference (Settings › Accessibility › Visual effects ›
/// Animation effects) at the start of each expression edit.</summary>
internal static class MotionPreferences
{
    private static readonly UISettings Settings = new();
    public static bool ReduceMotion => !Settings.AnimationsEnabled;
}
