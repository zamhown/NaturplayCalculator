# XAML 与界面状态

Windows 与 macOS 编译同一份计算器界面源码，位于 `ncalc/NaturplayCalculator.Desktop`：`MainView*.cs`（纸面与答案栏、手写、键台、动效、菜单、公式编辑）、`Controls`（公式画布、图标、羽毛标记、居中符号、输入桥接）和 `InstrumentStyles.xaml`（键帽与按钮的交互状态）。Mac 项目直接包含这些文件；Windows 项目 `ncalc/NaturplayCalculator` 以链接方式编译它们，不复制、不改写。几何由可移植的 `SurfaceLayout` 计算，键表来自 `ScientificKeypad`，计算经由 `CalculatorWorkspace` 与 NaturplayMath。

## 平台边界

界面只通过同名的静态边界访问系统，每个宿主各提供一份实现：macOS 在 `Platforms/Desktop`，Windows 在 `Platform`。

| 边界 | macOS | Windows |
| --- | --- | --- |
| `NativeWindow` | AppKit 语义色、外观、跨 Space 置顶、窗口诊断 | `SystemPalette` 按主题、强调色与高对比度解析同名语义色；标题栏按钮配色、画中画置顶、文件选择器所有者、包内 LocalFolder |
| `NativeKeyboard` | 本窗口的 AppKit 本地事件监听 | 本 UI 线程的键盘钩子：计算器键在 TextBox 之前消费，输入法与其他窗口的键保持原路径 |
| `NativeEditMenu` | 原生“编辑”菜单的撤销／重做 | 无菜单栏，Ctrl+Z、Ctrl+Shift+Z、Ctrl+Y 由同一撤销记录处理 |
| `NativeGestures` | 本窗口的 AppKit 本地事件监听：触控板的捏合，Uno 不转发这种事件 | 空实现；触控板的捏合由系统作为滚轮送到，走滚轮缩放 |
| `MotionPreferences` | “减少动态效果” | “动画效果”设置 |
| `InkMeter` | Skia 墨迹度量 | DirectWrite（Win2D）墨迹度量 |
| `FormulaView` 画布 | Uno `SKCanvasElement` | XAML 矢量元素（TextBlock、Path、Rectangle），在 Viewbox 任意缩放下保持清晰 |

公式的布局、补间、命中和全部绘制决定（墨色、作用域淡化、空槽、方框占位符的整像素对齐、选区并集、光标）在共享的 `FormulaView.cs` 与可移植的 `FormulaPaint`／`FormulaInk` 中完成，两端只把同一组绘制指令画到各自的画布上。公式使用 STIX Two：Mac 取系统字体，Windows 使用包内 `Assets/Fonts` 的同版本字体（SIL OFL 1.1）。界面文字分别使用 Helvetica Neue 与 Segoe UI Variable（旧系统为 Segoe UI）。

## 纸面

纸面只有一份实现，在 `MainView.Handwriting.cs`：一张可以移动和缩放的纸（算式与笔迹都按纸的坐标保存）和它下面的答案栏（预计算、过程、结果）。按键、键盘与手写编辑的是纸上的同一条算式，光标映射、选区和输入法锚点都取自这一条算式的排版；没有单独的手写模式。JSON、XML 与排不出版的文本显示在另一张文档页上。落点、视图、答案栏高度与指针手势的规则在可移植的 `HandwritingPlacement`、`SheetLayout` 与 `SheetPointer` 里，说明见 [手写输入](handwriting.md)。

## 毛玻璃

窗口整体使用系统材质：Mac 为 `NSVisualEffectView`，Windows 为 `SurfaceBackdrop`：基于 `DesktopAcrylicController` 的 Thin Acrylic（较低的着色与亮度不透明度），窗口失去焦点时仍保持磨砂，让桌面像 Mac 一样透出来。Windows 以普通透明度合成填充色、没有 AppKit 的 vibrancy，因此 `SystemPalette` 的键帽与悬停填充比 AppKit 高一档。整个界面按最终设备缩放栅格化（`NativeWindow.Rasterize`），避免 Viewbox 缩放后重采样发糊。毛玻璃只在纸面透出：工具栏与键盘站在不透明的仪表底板上（窗口色 92%），两者之间是一条发丝线。设置菜单的“系统毛玻璃”关闭后，两端都改用不透明的窗口色。关闭系统透明效果或进入高对比度时，Acrylic 回退为纯色。

## 键盘

键盘是少数几个大形状，而不是几十个各自带边的按钮：`SurfaceLayout.Cards` 给出函数、数字、运算的圆角卡片（竖屏三张、横屏四张、窄长两张），宿主按三档色调填充；卡片里的键平时只有字形，指针经过时浮出与卡片同心的圆角键帽，等号是唯一的饱和色键。2nd、ƒ、DEL、AC 与方向键组是同一高度的胶囊，站在卡片之外。键面上的单词（`FormulaInk.IsLabelText`）用界面无衬线字体书写，数学结构与符号保留 STIX。设计沿革与取舍见 [macOS 文档的“分区卡片”](macos.md)。

## 平台差异

只保留系统约定决定的差异：纸面上，Mac 的滚动（触控板双指滑动或滚轮）移动纸面，捏合或按住 ⌘ 滚动缩放，Windows 的滚轮缩放；Windows 的标题栏按钮在右侧，图钉位于其左侧并排除拖动命中；快捷键显示为 Ctrl／Alt／Shift（`ShortcutText`）；置顶在 Windows 上是画中画（`CompactOverlayPresenter`），取消后恢复普通窗口；Mac 保持跨 Space 置顶。Windows 继续支持单实例与 `ncalc:` 链接激活，表达式经 `MainView.OpenExpression` 计算。界面文字两端均为中文，计算错误使用共享的 `CalculatorMessages`。

## 验证

`FormulaPaintTests`、`SystemPaletteTests`、`ShortcutTextTests`、`CalculatorMessagesTests`、`LegacySessionSourceTests`、`SurfaceLayoutTests` 与 `KeyCardLayoutTests` 等可移植测试覆盖共享的绘制、配色、布局、卡片与会话来源规则。它们不能验证真实材质、字体光栅化、指针悬停或输入法候选窗，这些仍需在两个系统的实际窗口中检查。
