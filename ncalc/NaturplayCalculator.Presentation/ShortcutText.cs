#nullable enable
using System.Text;

namespace NaturplayCalculator.Presentation;

/// <summary>
/// The interface writes keyboard shortcuts once, in Mac notation (⌘L, ⇧⌘Z, ⌥→,
/// ⇧方向键). Windows names the same keys Ctrl, Alt and Shift, in that order.
/// </summary>
public static class ShortcutText
{
    public static string ForWindows(string text)
    {
        var result = new StringBuilder(text.Length + 16);
        for (int i = 0; i < text.Length;)
        {
            if (!IsModifier(text[i])) { result.Append(text[i++]); continue; }
            int start = i;
            bool command = false, shift = false, option = false;
            for (; i < text.Length && IsModifier(text[i]); i++)
            {
                command |= text[i] is '⌘' or '⌃';
                shift |= text[i] == '⇧';
                option |= text[i] == '⌥';
            }
            int key = KeyLength(text, i);
            // A modifier glyph without a key after it is literal text.
            if (key == 0) { result.Append(text, start, i - start); continue; }
            if (command) result.Append("Ctrl+");
            if (option) result.Append("Alt+");
            if (shift) result.Append("Shift+");
            result.Append(text, i, key);
            i += key;
        }
        return result.ToString();
    }

    private static bool IsModifier(char c) => c is '⌘' or '⇧' or '⌥' or '⌃';

    private static int KeyLength(string text, int at)
    {
        if (at >= text.Length) return 0;
        if (string.CompareOrdinal(text, at, "方向键", 0, 3) == 0) return 3;
        char c = text[at];
        return c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '←' or '→' or '↑' or '↓' ? 1 : 0;
    }
}
