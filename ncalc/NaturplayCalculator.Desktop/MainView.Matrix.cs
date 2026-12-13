using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    private int matrixRows = 2, matrixColumns = 2;

    private async Task ShowMatrixTemplateAsync()
    {
        if (!loaded || dialogOpen || nativePickerOpen || workspace.IsBusy) return;
        dialogOpen = true;
        try
        {
            var content = new StackPanel { Spacing = 16, Width = 280 };
            var dimensions = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
            dimensions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dimensions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dimensions.ColumnDefinitions.Add(new ColumnDefinition());
            dimensions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dimensions.ColumnDefinitions.Add(new ColumnDefinition());
            TextBox Dimension(string name, int value, int column)
            {
                var field = (ExpressionTextBox)SourceInput("");
                field.SuppressClearButton = true;
                field.Tag = name; field.Text = value.ToString(CultureInfo.InvariantCulture);
                field.TextAlignment = TextAlignment.Center; field.FontSize = 20; field.MaxLength = 3;
                ToolTipService.SetToolTip(field, $"{(column == 0 ? "行数" : "列数")}：1–{ExpressionLimits.MaxMatrixDimension}");
                var label = Text(column == 0 ? "行数" : "列数", 13, true);
                Grid.SetColumn(label, column); dimensions.Children.Add(label);
                var border = new Border { Child = field, Background = SystemBrush("controlBackgroundColor"), CornerRadius = new CornerRadius(6) };
                Grid.SetColumn(border, column); Grid.SetRow(border, 1); dimensions.Children.Add(border);
                return field;
            }
            var rows = Dimension("matrixRows", matrixRows, 0);
            var columns = Dimension("matrixColumns", matrixColumns, 2);
            var times = Text("×", 20, true);
            Grid.SetColumn(times, 1); Grid.SetRow(times, 1); dimensions.Children.Add(times); content.Children.Add(dimensions);
            var hint = Text($"行数、列数均支持 1–{ExpressionLimits.MaxMatrixDimension}。", 12, true);
            hint.TextWrapping = TextWrapping.Wrap; content.Children.Add(hint);
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = "插入矩阵", Content = content,
                PrimaryButtonText = "插入", CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary, RequestedTheme = RequestedTheme
            };
            bool Valid(TextBox field, out int value) => int.TryParse(field.Text, NumberStyles.None, CultureInfo.InvariantCulture, out value)
                && value >= 1 && value <= ExpressionLimits.MaxMatrixDimension;
            void Validate()
            {
                dialog.IsPrimaryButtonEnabled = Valid(rows, out _) && Valid(columns, out _);
                hint.Text = dialog.IsPrimaryButtonEnabled ? $"行数、列数均支持 1–{ExpressionLimits.MaxMatrixDimension}。"
                    : $"请输入 1–{ExpressionLimits.MaxMatrixDimension} 的整数。";
                hint.Foreground = SystemBrush(dialog.IsPrimaryButtonEnabled ? "secondaryLabelColor" : "systemRedColor");
            }
            rows.TextChanged += (_, _) => Validate(); columns.TextChanged += (_, _) => Validate();
            rows.Loaded += (_, _) => { rows.Focus(FocusState.Programmatic); rows.SelectAll(); };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary && Valid(rows, out int rowCount) && Valid(columns, out int columnCount))
            {
                matrixRows = rowCount; matrixColumns = columnCount;
                ApplyOperator("matrix", rowCount, columnCount);
            }
        }
        finally
        {
            dialogOpen = false;
            (formulaEdit == null ? input : formulaInput).Focus(FocusState.Programmatic);
        }
    }
}
