using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Desktop;

// While a formula is being written, the strip under the paper shows its value, calculated
// ahead of the equals key on a worker thread. It is drawn smaller and fainter than an answer,
// and a menu switch turns it off. The strip keeps its height while empty, so the paper does
// not move as the value comes and goes.
public sealed partial class MainView
{
    private Presentation.CalculatorWorkspace? previewSource;

    // Called whenever the formula is redrawn; the workspace calculates only what is new.
    private void RequestPreview()
    {
        var current = workspace;
        if (!ReferenceEquals(previewSource, current))
        {
            previewSource = current;
            current.PreviewChanged += () => { if (ReferenceEquals(current, workspace)) RenderStrip(); };
        }
        current.PreviewEnabled = showPreview;
        current.RequestPreview();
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
