using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Input;
using NaturplayCalculator.Presentation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    private Grid formulaStage = null!;
    private Canvas inputBridge = null!;
    private FormulaCaretSlot? selectionAnchor, selectionFocus, dragAnchor;
    private uint? dragPointer;
    private bool composing;
    private int compositionGeneration;
    private TextBox? compositionField;
    private Border compositionPreview = null!;
    private TextBlock compositionText = null!;
    private TextBlock? sourceFallback;

    private TextBox ActiveInput => formulaEdit == null ? input : formulaInput;
    private int SelectionStart => (formulaEdit?.ContentStart ?? 0) + ActiveInput.SelectionStart;

    private void BuildFormulaEditor(Grid display)
    {
        ResetFormulaSelection(); composing = false; compositionField = null;
        formulaStage = new Grid { Background = TransparentBrush() };
        formulaStage.Children.Add(formulaScroll!);
        inputBridge = new Canvas { IsHitTestVisible = false };
        formulaStage.Children.Add(inputBridge);
        display.Children.Add(formulaStage);
        input = CreateInputBridge("算式输入");
        input.Text = previousText = workspace.Session.Draft;
        input.TextChanged += OnInputChanged;
        input.SelectionChanged += (_, _) => { if (!composing) UpdateCaret(); };
        formulaInput = CreateInputBridge("公式局部输入");
        formulaInput.Visibility = Visibility.Collapsed;
        formulaInput.TextChanged += OnFormulaInputChanged;
        formulaInput.SelectionChanged += (_, _) =>
        {
            if (updating || composing || formulaEdit == null) return;
            formulaEdit.MoveCaret(formulaEdit.ContentStart + formulaInput.SelectionStart);
            UpdateCaret();
        };
        compositionText = Text("", 16);
        compositionText.TextDecorations = Windows.UI.Text.TextDecorations.Underline;
        compositionPreview = new Border
        {
            Child = compositionText, Background = SystemBrush("textBackgroundColor"),
            Padding = new Thickness(4, 2, 4, 2), CornerRadius = new CornerRadius(4), Visibility = Visibility.Collapsed
        };
        inputBridge.Children.Add(compositionPreview);
        // The stage survives formula rerenders (including resuming a result),
        // so pointer capture remains valid throughout a drag selection.
        formulaStage.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnFormulaPointerPressed), handledEventsToo: true);
        formulaStage.PointerMoved += OnFormulaPointerMoved;
        formulaStage.PointerReleased += (_, e) =>
        {
            if (dragPointer != e.Pointer.PointerId) return;
            dragPointer = null; dragAnchor = null; formulaStage.ReleasePointerCapture(e.Pointer);
        };
        formulaStage.PointerCaptureLost += (_, _) => { dragPointer = null; dragAnchor = null; };
        formulaStage.SizeChanged += (_, _) => PositionInputBridge();
        formulaScroll!.ViewChanged += (_, _) => PositionInputBridge();
        formulaStage.ContextFlyout = FormulaNavigationMenu();
        // The stage was built anew: the sheet for handwriting lies on the new one.
        inkSheet = null;
        if (handwriting) ShowInkSheet();
    }

    private TextBox CreateInputBridge(string name)
    {
        var field = (ExpressionTextBox)SourceInput("");
        field.SuppressClearButton = true;
        field.MinHeight = field.MinWidth = 0;
        field.Width = 2; field.Height = 32;
        field.Padding = new Thickness(0); field.Opacity = 0;
        // Uno requires IsTabStop for programmatic focus as well as Tab focus.
        field.IsTabStop = true;
        AutomationProperties.SetName(field, name);
        field.TextCompositionStarted += (_, _) => BeginComposition(field);
        field.TextCompositionChanged += (_, args) =>
        {
            int start = Math.Clamp(args.StartIndex, 0, field.Text.Length);
            compositionText.Text = field.Text.Substring(start, Math.Clamp(args.Length, 0, field.Text.Length - start));
            PositionInputBridge();
        };
        field.TextCompositionEnded += (_, _) =>
        {
            // Let Uno finish its selection and undo transaction before the
            // structured editor normalizes and rerenders the committed text.
            int generation = compositionGeneration;
            DispatcherQueue.TryEnqueue(() => { if (generation == compositionGeneration) FinishComposition(field); });
        };
        inputBridge.Children.Add(field);
        return field;
    }

    private void BeginComposition(TextBox field)
    {
        composing = true; compositionField = field;
        compositionGeneration++;
        compositionText.Text = ""; compositionPreview.Visibility = Visibility.Visible;
        inputFormula?.ShowCaret(null);
        PositionInputBridge();
    }

    private void FinishComposition(TextBox field)
    {
        if (!composing || compositionField != field) return;
        composing = false; compositionField = null;
        compositionPreview.Visibility = Visibility.Collapsed;
        if (ReferenceEquals(field, formulaInput)) OnFormulaInputChanged(field, null!);
        else OnInputChanged(field, null!);
        UpdateCaret();
        UpdateAdaptiveLayout();
    }

    private void PositionInputBridge()
    {
        if (inputBridge == null || input == null || formulaInput == null) return;
        // Keep the last candidate anchor until the replacement formula has
        // completed layout; do not briefly jump back to the empty-state origin.
        if (inputFormula is { IsLoaded: false }) return;
        var field = ActiveInput;
        Rect bounds = new(22, Math.Max(18, formulaStage.ActualHeight / 2 - 16), 2, 32);
        if (inputFormula is { IsLoaded: true } && formulaCaret != null)
            bounds = inputFormula.TransformToVisual(inputBridge).TransformBounds(inputFormula.CaretBounds(formulaCaret.Geometry));
        field.Width = 2; field.Height = Math.Max(24, bounds.Height);
        Canvas.SetLeft(field, Math.Clamp(bounds.X, 0, Math.Max(0, formulaStage.ActualWidth - 2)));
        Canvas.SetTop(field, Math.Clamp(bounds.Y, 0, Math.Max(0, formulaStage.ActualHeight - field.Height)));
        if (composing)
        {
            compositionPreview.MaxWidth = Math.Max(40, formulaStage.ActualWidth - 32);
            compositionPreview.Measure(new Size(compositionPreview.MaxWidth, double.PositiveInfinity));
            Canvas.SetLeft(compositionPreview, Math.Clamp(bounds.X, 0, Math.Max(0, formulaStage.ActualWidth - compositionPreview.DesiredSize.Width)));
            Canvas.SetTop(compositionPreview, Canvas.GetTop(field));
        }
    }

    private void ResetFormulaSelection() { selectionAnchor = selectionFocus = null; }

    private void OnFormulaPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (handwriting || dialogOpen || composing || !e.GetCurrentPoint(formulaStage).Properties.IsLeftButtonPressed) return;
        for (var element = e.OriginalSource as DependencyObject; element != null && element != formulaStage; element = VisualTreeHelper.GetParent(element))
            if (element is ScrollBar or ButtonBase) return;
        if (inputFormula == null || caretMap == null)
        {
            ActiveInput.Focus(FocusState.Pointer);
            if (sourceFallback != null) _ = ShowSourceEditorAsync();
            e.Handled = true; return;
        }
        var point = e.GetCurrentPoint(inputFormula).Position;
        var slot = caretMap.FromGeometry(inputFormula.HitTest(point.X, point.Y));
        if (Pressed(VirtualKey.Shift) && formulaCaret != null)
            SelectFormulaRange(selectionAnchor ?? formulaCaret, slot);
        else SelectFormulaCaret(slot);
        dragAnchor = selectionAnchor ?? formulaCaret;
        dragPointer = e.Pointer.PointerId;
        formulaStage.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnFormulaPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (dragPointer != e.Pointer.PointerId || dragAnchor == null || caretMap == null || inputFormula == null) return;
        var point = e.GetCurrentPoint(inputFormula).Position;
        var slot = caretMap.FromGeometry(inputFormula.HitTest(point.X, point.Y));
        SelectFormulaRange(dragAnchor, slot);
        e.Handled = true;
    }

    private void SelectFormulaRange(FormulaCaretSlot anchor, FormulaCaretSlot focus)
    {
        if (caretMap == null) return;
        var selection = caretMap.SelectBetween(anchor, focus);
        if (selection.Length == 0)
        {
            SelectFormulaCaret(caretMap.FromGeometry(selection.Focus.Geometry));
            return;
        }
        bool resumed = workspace.Session.DraftIsSolved;
        if (resumed) workspace.Edit(workspace.Session.Draft, WorkspaceEditContext.Preserve);
        updating = true;
        selectionAnchor = selection.Anchor; selectionFocus = selection.Focus;
        formulaCaret = selection.Focus;
        formulaEdit = new FormulaEditSession(input.Text, selection.Region, selection.Start);
        formulaInput.Text = formulaEdit.Buffer;
        UpdateFormulaInputVisibility();
        formulaInput.Select(selection.Start - formulaEdit.ContentStart, selection.Length);
        input.Select(selection.Start, selection.Length);
        updating = false;
        if (resumed) { RenderFormulas(); UpdateStatus(); QueueSave(); }
        else UpdateCaret();
        formulaInput.Focus(FocusState.Programmatic);
        RememberEditorPosition();
    }

    private void ExtendFormulaSelection(VirtualKey key)
    {
        if (caretMap == null || composing) return;
        var focus = selectionFocus ?? formulaCaret ?? caretMap.FromText(CaretPosition);
        var anchor = selectionAnchor ?? focus;
        var next = key switch
        {
            VirtualKey.Left => caretMap.MoveSelection(focus, -1),
            VirtualKey.Right => caretMap.MoveSelection(focus, 1),
            VirtualKey.Up => caretMap.MoveVertical(focus, -1),
            VirtualKey.Down => caretMap.MoveVertical(focus, 1),
            VirtualKey.Home => caretMap.RowBoundary(focus, false),
            VirtualKey.End => caretMap.RowBoundary(focus, true),
            _ => focus
        };
        SelectFormulaRange(anchor, next);
    }

    private void SelectAllFormula()
    {
        if (caretMap != null)
            SelectFormulaRange(caretMap.FromText(0, preferRootScope: true), caretMap.FromText(input.Text.Length, preferRootScope: true));
        else { ActiveInput.SelectAll(); ActiveInput.Focus(FocusState.Programmatic); }
    }

    // The clipboard carries the formula as standard TeX, exactly as the page shows it. The
    // text the calculator stores is its own business and does not leave the editor.
    private string? SelectedFormulaText()
    {
        var field = ActiveInput;
        if (field.SelectionLength == 0) return null;
        string selected = field.Text.Substring(field.SelectionStart, field.SelectionLength);
        return IsLiteralTypingContext(field.Text, field.SelectionStart) ? selected : ExpressionPreview.ToTex(selected) ?? selected;
    }

    private void CopyFormulaSelection()
    {
        if (SelectedFormulaText() is { } text) SetClipboard(text);
    }

    private void CutFormulaSelection()
    {
        if (ActiveInput.SelectionLength == 0) return;
        CopyFormulaSelection();
        DeleteScientific(true);
    }

    private async Task PasteFormulaAsync()
    {
        try
        {
            var data = Clipboard.GetContent();
            if (!data.Contains(StandardDataFormats.Text)) return;
            string text = await data.GetTextAsync();
            var field = ActiveInput;
            int start = field.SelectionStart;
            if (!IsLiteralTypingContext(field.Text, start))
            {
                // TeX is read back into the formula it shows; anything unreadable is refused
                // rather than typed in as text. A complete plain formula from elsewhere gets
                // the pair that the keypad writes with every fraction.
                if (TexSourceReader.LooksLikeTex(text))
                {
                    if (!TexSourceReader.TryRead(text, out string read)) { notification = "剪贴板里的内容不是可识别的公式"; UpdateStatus(); return; }
                    text = read;
                }
                else if (field.Text.Length == field.SelectionLength) text = SourceCanonicalizer.Normalize(text);
            }
            string replacement = field.Text.Remove(start, field.SelectionLength).Insert(start, text);
            if (formulaEdit != null) ApplyEdit(formulaEdit.ReplaceBuffer(replacement, start + text.Length));
            else ApplyEdit(InputEditor.Insert(replacement, start + text.Length, 0, ""));
        }
        catch (Exception ex) { notification = "粘贴失败：" + ex.Message; UpdateStatus(); }
    }

    private void MoveToParentScopeAfter() => MoveToParentScope();

    private async Task ShowSourceEditorAsync()
    {
        if (dialogOpen || nativePickerOpen || composing) return;
        dialogOpen = true;
        try
        {
            var editor = (ExpressionTextBox)SourceInput("写下一个算式，或粘贴 JSON / XML");
            editor.SuppressClearButton = true;
            editor.AcceptsReturn = true; editor.TextWrapping = TextWrapping.Wrap;
            editor.MinHeight = 160; editor.MaxHeight = 320;
            editor.Width = Math.Max(200, Math.Min(360, ActualWidth - 96));
            editor.VerticalContentAlignment = VerticalAlignment.Top;
            editor.Text = workspace.Session.Draft;
            AutomationProperties.SetName(editor, "完整表达式文本");
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = "文本编辑", Content = editor,
                PrimaryButtonText = "应用", CloseButtonText = "取消", RequestedTheme = RequestedTheme,
                DefaultButton = ContentDialogButton.None
            };
            int caret = CaretPosition, length = ActiveInput.SelectionLength;
            dialog.Opened += (_, _) => { editor.Focus(FocusState.Programmatic); editor.Select(Math.Min(caret, editor.Text.Length), length); };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                formulaEdit = null;
                // Text written by hand gets the pair that the keypad writes with every fraction.
                string text = SourceCanonicalizer.Normalize(editor.Text);
                ApplyEdit(InputEditor.Insert(text, text == editor.Text ? editor.SelectionStart : text.Length, 0, ""), focus: false);
            }
        }
        finally
        {
            dialogOpen = false;
            ActiveInput.Focus(FocusState.Programmatic); UpdateCaret();
        }
    }
}
