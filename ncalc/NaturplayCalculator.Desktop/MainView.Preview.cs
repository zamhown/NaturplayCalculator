using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Desktop;

// While a formula is being written, the line below it shows its value, calculated ahead of
// the equals key on a worker thread. It is drawn smaller and fainter than an answer, and a
// menu switch turns it off. The row keeps its height while empty, so the formula does not
// move as its value comes and goes.
public sealed partial class MainView
{
    private Border? previewRow;
    private Presentation.CalculatorWorkspace? previewSource;

    // Called whenever the formula is redrawn; the workspace calculates only what is new.
    private void RequestPreview()
    {
        var current = workspace;
        if (!ReferenceEquals(previewSource, current))
        {
            previewSource = current;
            current.PreviewChanged += () => { if (ReferenceEquals(current, workspace)) UpdatePreviewRow(); };
        }
        current.PreviewEnabled = showPreview;
        current.RequestPreview();
    }

    private void AddPreviewRow(double type)
    {
        if (!showPreview || workspace.DisplayResult != null) return;
        previewRow = new Border { MinHeight = 30 * type, IsHitTestVisible = false };
        formulas.Children.Add(previewRow);
        UpdatePreviewRow();
    }

    private void UpdatePreviewRow()
    {
        RenderStrip();
        UpdatePaperPreviewRow();
    }

    private void UpdatePaperPreviewRow()
    {
        if (previewRow == null) return;
        previewRow.Child = null;
        AutomationProperties.SetName(previewRow, "");
        if (workspace.Preview is not { } value) return;
        try
        {
            var formula = NewFormula("= " + new ExpressionTexFormatter().Format(value.Expression, true, true).Latex, 24 * renderedFormulaScale, true);
            formula.IsHitTestVisible = false;
            previewRow.Child = new ScrollViewer
            {
                Content = formula, Opacity = .75, IsHitTestVisible = false, IsTabStop = false, HorizontalAlignment = HorizontalAlignment.Left,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollMode = ScrollMode.Disabled, VerticalScrollMode = ScrollMode.Disabled
            };
            AutomationProperties.SetName(previewRow, "预计算结果 " + value.DisplayText);
        }
        catch (Exception ex) when (ex is TexParseException || ex is ArgumentException || ex is InvalidOperationException) { }
    }

    private void ChangeMode(CalculationMode mode)
    {
        if (workspace.Session.Mode == mode) return;
        // An answer that was asked for with the equals key is calculated again in the new mode.
        // A formula still being written only gets its preview in the new mode.
        var recalculation = workspace.ChangeModeAsync(mode);
        Refresh(); QueueSave();
        if (!recalculation.IsCompleted) _ = FinishRecalculationAsync(recalculation);
    }

    private async Task FinishRecalculationAsync(Task<bool> recalculation)
    {
        await recalculation;
        Refresh(); QueueSave();
    }
}
