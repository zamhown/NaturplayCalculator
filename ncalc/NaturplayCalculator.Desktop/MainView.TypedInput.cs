using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    private void InstallNativeScientificKeyboard() => NativeKeyboard.Install(NativeWindow.CalculatorWindowHandle, TryHandleNativeScientificKey);

    private bool TryHandleNativeScientificKey(NativeKeyboard.Key key)
    {
        if (!loaded || dialogOpen || composing || nativePickerOpen || !IsEnabled || !HasScientificKeyboardFocus()) return false;
        if (key.Command)
        {
            // Capture formula-wide shortcuts before the hidden local buffer
            // handles Select All, or a queued XAML event loses its modifier flags.
            if (key.Option) return false;
            switch (key.Text.ToLowerInvariant())
            {
                case "a" when !key.Shift: SelectAllFormula(); return true;
                case "l" when !key.Shift: _ = ShowSourceEditorAsync(); return true;
                case "c" when key.Shift: CopyResult(); return true;
                // The native field would copy and paste the stored text; the formula is TeX.
                case "c": CopyFormulaSelection(); return true;
                case "x" when !key.Shift: CutFormulaSelection(); return true;
                case "v" when !key.Shift: _ = PasteFormulaAsync(); return true;
                default: return false;
            }
        }
        var field = formulaEdit == null ? input : formulaInput;
        bool literal = IsLiteralTypingContext(field.Text, Math.Clamp(field.SelectionStart, 0, field.Text.Length));
        if (literal && key.Code is not VirtualKey.Enter and not VirtualKey.Escape) return false;
        EchoKey(key);
        if (key.Shift && !key.Option && key.Code is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down or VirtualKey.Home or VirtualKey.End)
        {
            ExtendFormulaSelection(key.Code); return true;
        }
        if (!key.Shift && key.Option && key.Code is VirtualKey.Left or VirtualKey.Right)
        {
            MoveToParentScope(key.Code == VirtualKey.Right); ConsumeShift(); return true;
        }
        if (!key.Shift && !key.Option && key.Code is VirtualKey.Left or VirtualKey.Right or VirtualKey.Up or VirtualKey.Down)
        {
            NavigateFormula(key.Code); return true;
        }
        if (!key.Shift && !key.Option && key.Code is VirtualKey.Back or VirtualKey.Delete)
        {
            DeleteScientific(key.Code == VirtualKey.Back); ConsumeShift(); return true;
        }
        if (!key.Shift && !key.Option && key.Code is VirtualKey.Home or VirtualKey.End
            && formulaCaret != null && caretMap != null && formulaEdit != null)
        {
            SelectFormulaCaret(caretMap.RowBoundary(formulaCaret, key.Code == VirtualKey.End));
            ConsumeShift(); return true;
        }
        if (!key.Option && !key.Shift && key.Code == VirtualKey.Enter)
        {
            _ = CalculateAsync(); return true;
        }
        if (!key.Option && !key.Shift && key.Code == VirtualKey.Escape)
        {
            if (workspace.IsBusy) { workspace.Cancel(); UpdateStatus(); } else ClearPage();
            return true;
        }
        return !key.Option && TryApplyScientificCharacter(key.Text);
    }

    private bool HasScientificKeyboardFocus()
    {
        // XAML flyouts live in a separate visual tree. Their arrows and text
        // belong to the menu, not to the calculator behind it.
        if (XamlRoot == null) return false;
        if (VisualTreeHelper.GetOpenPopupsForXamlRoot(XamlRoot).Any(popup => popup.IsOpen && popup.IsLightDismissEnabled)) return false;
        for (var element = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
            element != null; element = VisualTreeHelper.GetParent(element))
            if (ReferenceEquals(element, this)) return true;
        return false;
    }

    private bool TryHandleScientificKey(KeyRoutedEventArgs e, bool command, bool shift, bool option)
    {
        // Clipboard insertion and IME composition stay with the native editor.
        // This path handles a physical key event, never a TextChanged rewrite.
        if (command || option) return false;
        string character = OperatingSystem.IsMacOS() ? NativeWindow.CurrentKeyText
            : !shift && e.Key == VirtualKey.Divide ? "/"
            : !shift && e.Key == VirtualKey.Subtract ? "-" : "";
        // CurrentEvent can be empty when Uno forwards a queued key. Only use
        // the US slash location as fallback when no layout text is available.
        if (character.Length == 0 && !shift && (e.Key == VirtualKey.Divide || (int)e.Key == 191)) character = "/";
        if (!TryApplyScientificCharacter(character)) return false;
        e.Handled = true;
        return true;
    }

    private bool TryApplyScientificCharacter(string character)
    {
        if (character is not "/" and not "-" and not "^" and not "(" and not ")") return false;

        var field = formulaEdit == null ? input : formulaInput;
        string source = field.Text;
        int caret = Math.Clamp(field.SelectionStart, 0, source.Length);
        if (IsLiteralTypingContext(source, caret)) return false;

        // Uno 7.0.65 maps Mac scan code 44 ('/') to unnamed VirtualKey 191,
        // while the numeric keypad uses Divide. Key 191 also names a different
        // key on ISO layouts; AppKit's actual character disambiguates them and
        // lets Shift-'?' remain text instead of becoming division.
        // Minus after an operator signs the operand that follows; the editor decides.
        // Parentheses and the power sign are structures, written in pairs and with their slot:
        // typed on the keyboard they are the same keys as on the keypad.
        Key(character switch { "/" => "÷", "^" => "xʸ", _ => character });
        return true;
    }

    private static bool IsLiteralTypingContext(string source, int caret)
    {
        string leading = source.TrimStart();
        if (leading.StartsWith('{') || leading.StartsWith('<')) return true;
        bool comment = false;
        for (int i = 0; i < caret; i++)
        {
            if (comment && source[i] == '\\') { i++; continue; }
            if (source[i] == '[') comment = true;
            else if (source[i] == ']') comment = false;
        }
        return comment;
    }
}
