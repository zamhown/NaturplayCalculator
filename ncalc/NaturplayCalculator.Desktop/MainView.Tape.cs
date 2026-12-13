using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.History;

namespace NaturplayCalculator.Desktop;

// The page shows the formula being written and nothing of earlier calculations; those
// are in the history. A new result rises into place below its formula.
public sealed partial class MainView
{
    private string? risenResult;

    // A new result rises from below the formula and settles in place.
    private void Rise(UIElement row, string code)
    {
        if (risenResult == code) return;
        risenResult = code;
        if (Calm) return;
        var offset = new TranslateTransform();
        row.RenderTransform = offset;
        var board = new Storyboard();
        Animate(board, offset, "Y", 0, 380, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .45 }, from: 22);
        Animate(board, row, "Opacity", 1, 260, from: 0);
        board.Begin();
    }
}
