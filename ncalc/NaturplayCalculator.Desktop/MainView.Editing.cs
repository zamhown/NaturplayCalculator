using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Input;
using Windows.System;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    private Button? undoButton, redoButton;
    private EditorSymbol? menuSymbol;
    private Grid? editingTools;
    private Grid? replayPad;
    private Border? padCapsule;
    private readonly List<EditorSymbol> directionSymbols = new();
    private readonly List<RepeatButton> directionButtons = new();
    private readonly List<EditorSymbol> editingSymbols = new();
    private bool nativeEditMenuInstalled;
    private sealed record EditorSnapshot(string Source, int Caret, int SelectionLength, FormulaEditSession? Formula,
        FormulaCaretSlot? Anchor, FormulaCaretSlot? Focus);

    private void RememberEditorPosition()
    {
        if (!loaded || updating || input == null || input.Text != workspace.Session.Draft
            || formulaEdit != null && formulaEdit.Source != input.Text) return;
        var field = formulaEdit == null ? input : formulaInput;
        workspace.EditorState = new EditorSnapshot(input.Text, CaretPosition, field.SelectionLength, formulaEdit?.Clone(), selectionAnchor, selectionFocus);
    }

    private bool RestoreEditorPosition(object? state)
    {
        if (state is not EditorSnapshot saved || saved.Source != workspace.Session.Draft) return false;
        updating = true;
        selectionAnchor = saved.Anchor; selectionFocus = saved.Focus;
        formulaEdit = saved.Formula?.Clone();
        input.Select(saved.Caret, formulaEdit == null ? saved.SelectionLength : 0);
        if (formulaEdit != null)
        {
            formulaInput.Text = formulaEdit.Buffer;
            formulaInput.Select(Math.Clamp(saved.Caret - formulaEdit.ContentStart, 0, formulaInput.Text.Length), saved.SelectionLength);
        }
        UpdateFormulaInputVisibility();
        updating = false;
        UpdateCaret();
        (formulaEdit == null ? input : formulaInput).Focus(FocusState.Programmatic);
        RememberEditorPosition();
        return true;
    }

    private Grid Navigation()
    {
        editingSymbols.Clear();
        directionSymbols.Clear(); directionButtons.Clear();
        var row = editingTools = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        undoButton = EditingButton(EditorSymbolKind.Undo, Keys("撤销  ⌘Z"), UndoEdit);
        row.Children.Add(undoButton);
        // The four arrows share one capsule between undo and redo, level with the
        // control capsules on either side. Help lives in the ≡ menu.
        var pad = replayPad = new Grid();
        padCapsule = new Border { Background = ControlFill(), IsHitTestVisible = false };
        Grid.SetColumnSpan(padCapsule, 4); pad.Children.Add(padCapsule);
        foreach (var (kind, direction, help) in new[]
        {
            (EditorSymbolKind.Previous, VirtualKey.Left, "向左移动；结果后编辑原式末尾"),
            (EditorSymbolKind.ChevronUp, VirtualKey.Up, "向上移动；结果后查看更早记录"),
            (EditorSymbolKind.ChevronDown, VirtualKey.Down, "向下移动；结果后查看较新记录"),
            (EditorSymbolKind.Next, VirtualKey.Right, "向右移动；结果后编辑原式开头")
        })
        {
            var arrow = DirectionButton(kind, direction, help);
            pad.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(arrow, pad.ColumnDefinitions.Count - 1);
            pad.Children.Add(arrow);
        }
        Grid.SetColumn(pad, 1); row.Children.Add(pad);
        redoButton = EditingButton(EditorSymbolKind.Redo, Keys(OnWindows("重做  ⇧⌘Z", "重做  ⌘Y")), RedoEdit);
        Grid.SetColumn(redoButton, 2); row.Children.Add(redoButton);
        UpdateEditorTools(); UpdateEditorToolSizes();
        return row;
    }

    private RepeatButton DirectionButton(EditorSymbolKind kind, VirtualKey direction, string help)
    {
        var button = new RepeatButton
        {
            Style = NativeWindow.Style("InstrumentDirectionStyle"), Delay = 400, Interval = 75,
            Background = TransparentBrush(), BorderBrush = TransparentBrush(), BorderThickness = new Thickness(0),
            Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, CornerRadius = new CornerRadius(5),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch
        };
        var symbol = new EditorSymbol(kind, SystemBrush("labelColor"));
        directionSymbols.Add(symbol); directionButtons.Add(button); button.Content = symbol;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, help);
        ToolTipService.SetToolTip(button, help);
        button.Click += (_, _) => NavigateFormula(direction);
        return button;
    }

    private Button EditingButton(EditorSymbolKind kind, string help, Action action)
    {
        var button = Button("", action, help);
        var glyph = new EditorSymbol(kind, SystemBrush("labelColor"));
        editingSymbols.Add(glyph); button.Content = glyph;
        button.Padding = new Thickness(0);
        button.HorizontalAlignment = HorizontalAlignment.Center; button.VerticalAlignment = VerticalAlignment.Center;
        ToolTipService.SetToolTip(button, help);
        return button;
    }

    private void UpdateEditorToolSizes()
    {
        UpdateMenuSymbolSize();
        // The navigation rectangle is in design units. Glyphs use the key type
        // scale, so they stay legible in a small window yet fit their own row.
        double type = layout.TypeScale, width = Math.Min(layout.Navigation.Width, 260), control = ControlHeight(layout.Navigation.Height);
        double pad = Math.Clamp(width * .56, 104, 196), side = Math.Max(1, Math.Min(control, (width - pad) / 2 - 2));
        if (editingTools != null) { editingTools.MaxWidth = width; editingTools.Height = control; }
        if (replayPad != null) { replayPad.Width = pad; replayPad.Height = control; }
        if (padCapsule != null) padCapsule.CornerRadius = new CornerRadius(control / 2);
        foreach (var button in directionButtons)
        {
            button.Margin = new Thickness(KeyCapInset);
            button.CornerRadius = new CornerRadius(Math.Max(0, control / 2 - KeyCapInset));
        }
        // Undo and redo are round, like the ends of the capsule between them.
        foreach (var button in new[] { undoButton, redoButton })
            if (button != null) { button.Width = button.Height = side; button.CornerRadius = new CornerRadius(side / 2); }
        double icon = Math.Max(1, Math.Min(20 * type, control * .5));
        foreach (var symbol in editingSymbols) symbol.Width = symbol.Height = icon;
        double arrow = icon * .9;
        foreach (var symbol in directionSymbols) symbol.Width = symbol.Height = arrow;
    }

    private void UpdateMenuSymbolSize()
    {
        if (menuSymbol == null || equalsKey == null) return;
        var label = KeyLabel(equalsKey);
        double inkWidth = CenteredSymbol.InkWidth(label);
        if (inkWidth <= 0) return;
        var box = (Viewbox)equalsKey.Content;
        double shrink = label.ActualWidth > 0 && label.ActualHeight > 0
            ? Math.Min(1, Math.Min(box.ActualWidth / label.ActualWidth, box.ActualHeight / label.ActualHeight)) : 1;
        if (shrink <= 0) return;
        // The vector's round caps occupy 19.6 of its 20 design units. The toolbar
        // is scaled by ToolbarScale, so divide it out to match the visible ink.
        menuSymbol.Width = inkWidth * shrink * 20 / 19.6 / layout.ToolbarScale;
        menuSymbol.Height = menuSymbol.Width * .8;
    }

    private void UpdateEditorTools()
    {
        bool available = loaded && !dialogOpen && !nativePickerOpen;
        if (undoButton != null) undoButton.IsEnabled = available && workspace.CanUndo;
        if (redoButton != null) redoButton.IsEnabled = available && workspace.CanRedo;
        foreach (var direction in directionButtons) direction.IsEnabled = available;
        if (nativeEditMenuInstalled) NativeEditMenu.Update(available && workspace.CanUndo, available && workspace.CanRedo);
    }

    private void UndoEdit() => RestoreEdit(false);
    private void RedoEdit() => RestoreEdit(true);
    private void RestoreEdit(bool redo)
    {
        if (!loaded || dialogOpen || nativePickerOpen) return;
        RememberEditorPosition();
        string before = workspace.Session.Draft;
        bool local = formulaEdit != null;
        int priorCaret = CaretPosition, priorLength = (local ? formulaInput : input).SelectionLength;
        int? scopeStart = formulaEdit?.ContentStart, scopeEnd = formulaEdit?.ContentEnd;
        bool rootScope = formulaEdit?.IsScoped == false;
        if (!(redo ? workspace.Redo() : workspace.Undo())) return;
        var savedEditor = workspace.EditorState;
        string after = workspace.Session.Draft;
        int suffix = 0;
        while (suffix < before.Length && suffix < after.Length && before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        int caret = before == after ? priorCaret : Math.Clamp(after.Length - suffix, 0, after.Length);
        int length = before == after ? priorLength : 0;
        SyncInput(); input.Select(caret, length); Refresh(); QueueSave();
        if (RestoreEditorPosition(savedEditor)) return;
        if (local && !workspace.Session.DraftIsSolved && caretMap != null)
        {
            // First retain the same visual container. At its final source index,
            // a shorter nested exponent can otherwise win AfterEdit's tie-break.
            int restoredEnd = scopeEnd!.Value + after.Length - before.Length;
            var restoredScope = caretMap.Slots.Where(slot =>
            {
                if (slot.Region == null) return false;
                FormulaEditSession.GetContentRange(after, slot.Region, out int start, out int end);
                return start == scopeStart && end == restoredEnd;
            }).OrderBy(slot => Math.Abs(slot.TextIndex - caret)).FirstOrDefault();
            // A fraction denominator and the parent row can share a source
            // index, including in the middle of the expression. Retain the
            // root buffer after undoing an edit made just after leaving it.
            SelectFormulaCaret(rootScope && priorCaret == before.Length
                ? caretMap.FromText(after.Length)
                : rootScope && priorCaret == 0 ? caretMap.FromText(0)
                : rootScope ? caretMap.FromText(caret, preferRootScope: true)
                : restoredScope ?? caretMap.AfterEdit(caret, scopeStart, scopeEnd));
            if (formulaEdit != null && length > 0)
            {
                int start = Math.Clamp(caret - formulaEdit.ContentStart, 0, formulaInput.Text.Length);
                formulaInput.Select(start, Math.Min(length, formulaInput.Text.Length - start));
            }
        }
        else input.Focus(FocusState.Programmatic);
    }

    private MenuFlyout FormulaNavigationMenu()
    {
        var menu = new MenuFlyout();
        MenuItem(menu, "上一个公式位置  ←", () => MoveInputCaret(-1));
        MenuItem(menu, "下一个公式位置  →", () => MoveInputCaret(1));
        MenuItem(menu, Keys("复制为 TeX  ⌘C"), CopyFormulaSelection);
        MenuItem(menu, Keys("粘贴  ⌘V"), () => _ = PasteFormulaAsync());
        MenuItem(menu, Keys("全选  ⌘A"), SelectAllFormula);
        MenuItem(menu, Keys("文本编辑…  ⌘L"), () => _ = ShowSourceEditorAsync());
        return menu;
    }
}
