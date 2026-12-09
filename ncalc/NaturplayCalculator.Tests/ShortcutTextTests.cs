using NaturplayCalculator.Presentation;
using Xunit;

namespace NaturplayCalculator.Tests;

public sealed class ShortcutTextTests
{
    [Theory]
    [InlineData("撤销  ⌘Z", "撤销  Ctrl+Z")]
    [InlineData("重做  ⇧⌘Z", "重做  Ctrl+Shift+Z")]
    [InlineData("复制结果  ⌘⇧C", "复制结果  Ctrl+Shift+C")]
    [InlineData("退出当前结构  ⌥→", "退出当前结构  Alt+→")]
    [InlineData("拖动或 ⇧方向键选择；⌥← 返回结构之前", "拖动或 Shift+方向键选择；Alt+← 返回结构之前")]
    [InlineData("⌘L 文本编辑    ⌘A 全选算式    ⌘S 导出公式", "Ctrl+L 文本编辑    Ctrl+A 全选算式    Ctrl+S 导出公式")]
    [InlineData("⌘Z 撤销，⇧⌘Z 重做。", "Ctrl+Z 撤销，Ctrl+Shift+Z 重做。")]
    [InlineData("↵ 计算    esc 清空 / 取消计算", "↵ 计算    esc 清空 / 取消计算")]
    [InlineData("单独的 ⌘ 与末尾的⇧", "单独的 ⌘ 与末尾的⇧")]
    public void MacShortcutNotationBecomesWindowsKeyNames(string mac, string windows) =>
        Assert.Equal(windows, ShortcutText.ForWindows(mac));
}
