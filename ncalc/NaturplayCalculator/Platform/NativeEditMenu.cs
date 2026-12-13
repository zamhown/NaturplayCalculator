namespace NaturplayCalculator.Desktop;

/// <summary>Windows has no application menu bar. The routed key handler serves
/// Ctrl+Z, Ctrl+Shift+Z and Ctrl+Y from the same workspace history.</summary>
internal static class NativeEditMenu
{
    public static bool Install(Action undoAction, Action redoAction) => false;
    public static void Update(bool undoAvailable, bool redoAvailable) { }
}
