using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.History;

namespace NaturplayCalculator.Desktop;

// Recent calculations stay on the page above the one being written, receding
// with age like a paper tape; clicking one brings it back. A menu switch hides it.
public sealed partial class MainView
{
    private readonly Dictionary<HistoryRecord, (double Type, int Age, UIElement Row)> tapeRows = new();
    private string? risenResult;

    private List<UIElement> TapeRows(double type)
    {
        var rows = new List<UIElement>();
        if (!showTape) { tapeRows.Clear(); return rows; }
        // The page belongs to the formula being written: one recent row for each
        // 60 pt of page beyond 240 pt, at most four.
        int room = Math.Clamp((int)((layout.Page.Height * layout.Scale - 240) / 60), 0, 4);
        var records = workspace.Session.History.AsEnumerable().Reverse()
            .Skip(workspace.Session.DraftIsSolved ? 1 : 0).Take(room).Reverse().ToList();
        for (int i = 0; i < records.Count; i++)
        {
            int age = records.Count - 1 - i;
            if (!tapeRows.TryGetValue(records[i], out var cached) || cached.Type != type || cached.Age != age)
                tapeRows[records[i]] = cached = (type, age, TapeRow(records[i], age, type));
            rows.Add(cached.Row);
        }
        foreach (var stale in tapeRows.Keys.Except(records).ToList()) tapeRows.Remove(stale);
        return rows;
    }

    private UIElement TapeRow(HistoryRecord record, int age, double type)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var source = Text(record.Input, 12 * layout.ChromeScale, true);
        source.TextTrimming = TextTrimming.CharacterEllipsis; source.MaxWidth = Math.Max(80, layout.Page.Width * .45);
        content.Children.Add(source);
        if (record.Answer != null)
        {
            try
            {
                var answer = NewFormula("= " + new ExpressionTexFormatter().Format(record.Answer.Expression, true, true).Latex, 18 * type, true);
                answer.IsHitTestVisible = false; answer.VerticalAlignment = VerticalAlignment.Center;
                content.Children.Add(answer);
            }
            catch (TexParseException) { content.Children.Add(Text("= " + record.Answer.DisplayText, 15 * type, true)); }
        }
        var row = Button("", () => { workspace.Recall(record); SyncInput(); Refresh(); QueueSave(); }, "恢复 " + record.Input);
        row.Content = content; row.HorizontalAlignment = HorizontalAlignment.Left;
        row.Padding = new Thickness(0, 2, 8, 2); row.MaxWidth = Math.Max(120, layout.Page.Width - 40);
        // Older rows recede; the newest sits just above the formula being written.
        row.Opacity = Math.Max(.3, .75 - .15 * age);
        return row;
    }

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
