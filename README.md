# Naturplay Calculator

Windows WinUI 3 / macOS Uno 自然书写计算器，支持数值计算、符号计算、复数、矩阵、统计，以及 JSON / XML 树形查看器。Windows 与 Mac 共用同一套计算器界面源码：Windows 窗口背后使用系统 Acrylic 毛玻璃，Mac 使用 AppKit 原生毛玻璃；两者复用相同的计算与公式排版内核。

[开发与验证](docs/development.md) · [macOS 构建与验收](docs/macos.md) · [文档导航](docs/README.md) · [贡献指南](CONTRIBUTING.md) · [安全报告](SECURITY.md)

## 仓库结构

- `ncalc/`：当前计算器解决方案、WinUI 应用、公共库与回归测试。
- `scripts/`：统一构建、测试、工作流校验、MSIX 校验与隔离预览入口。
- `docs/`：架构、开发流程与 Windows 人工验收文档。
- `.github/`：CI、依赖更新和 Issue / PR 模板。
- `math/`：[独立数学实验库](math/README.md)，使用 .NET 10 和独立 CI，不属于当前应用构建。

首次贡献请先运行 `./scripts/check-repo.ps1` 和 `./scripts/test-scripts.ps1`。PowerShell 脚本要求 7.2+；Mac 应用可直接用 `./scripts/build-macos.sh --run` 构建并启动。

## 计算模式

在菜单「计算设置」中切换「数值计算」和「符号计算」，勾选标记表示当前模式。默认数值模式保持双精度近似计算；符号模式使用精确有理数，保留分数、根式和未声明的变量。结果仍以自然书写方式排版，复制时使用可重新解析的表达式。

| 输入 | 符号模式结果 |
| --- | --- |
| `1/3+1/6` | `1/2` |
| `0.1+0.2` | `3/10` |
| `sqrt(8)` | `2√2` |
| `1/sqrt(2)` | `√2/2` |
| `(a+b)c+bc` | `ac+2bc` |
| `(a+b)^2` | `a²+2ab+b²` |
| `(x²-1)/(x-1)`（输入时用 `^2`） | `x+1`，保留 `x-1 ≠ 0` |
| `sqrt(x^2)` | `Abs(x)` |
| `sin(pi/6)`（RAD） / `sin(30)`（DEG） | `1/2` |

变量默认是实数，使用单个字母，不需要声明；相邻字母相乘，例如 `bc` 是 `b*c`。`π` / `pi`、`e`、`i`、`Ans` 和函数名保留特殊含义；`^T` 表示转置。默认化简采用展开乘积、合并同类项、约分和根式整理。支持精确矩阵运算、行列式及常见三角常量。

历史条目保存各自的计算模式、角度模式、精确结果、原始 Ans 和适用条件。浏览历史不会重新计算或改变 Ans。数值结果同时保留精确值：显示的是认证的有效数字，Ans 和后续计算使用精确值（例如 `sqrt(2)` 之后 `Ans^2` 得 2）。数值模式可以近似求值不含未赋值变量的 Ans，条件中的变量随结果保留。旧版本会话里的双精度数值按最短往返十进制表示导入为精确值。

未求值的三角函数仍显示标准的 `sin`、`cos` 等名称，公式下方单独说明角度单位。符号结果会保存固定的角度含义，切换 DEG / RAD 不会改变已有结果或 Ans 的含义。

符号化简使用确定的规则，并不承诺所有表达式都存在唯一的「最简式」。不能继续化简的函数保留为表达式；不进行通用因式分解、方程求解或求导。矩阵幂的指数必须是已知整数；含变量的矩阵秩保留为 `rank(...)`，矩阵逆保留消元所需的非零条件。函数消去、分式约分会保留适用条件，续算和保存也不会丢失这些条件。

## 构建和测试

项目先按 [微软的 UWP 现代 .NET 迁移指南](https://learn.microsoft.com/zh-cn/windows/uwp/dotnet-native/modernize-uwp-apps-with-dotnet) 升级到 .NET 10，现已进一步迁移为 WinUI 3 / Windows App SDK 2.6.5。Windows 界面与 Mac 版编译同一份 `NaturplayCalculator.Desktop` 界面源码（纸面、键台、动效、纸带、菜单与公式编辑），只有平台边界不同；整扇窗口使用 `DesktopAcrylicBackdrop`（系统 Acrylic），关闭“系统毛玻璃”时改用不透明窗口色。AppKit 语义色在 Windows 上由 `SystemPalette` 按主题、强调色和高对比度解析；公式使用随包附带的 STIX Two 字体（SIL OFL 1.1，许可见 `ncalc/NaturplayCalculator/Assets/Fonts/OFL.txt`），与 Mac 系统自带的 STIX Two 相同。快捷键按 Windows 习惯显示为 Ctrl / Alt / Shift。

完整构建需要 Windows、Visual Studio 2026 的 Windows 应用开发工具与 C++ 桌面开发工具（Native AOT 链接器）、Windows SDK `10.0.26100.0` 和 .NET 10 SDK。本地验证版本为 SDK `10.0.403`；`global.json` 以 10.0.403 为基线，允许同一功能版本内的稳定补丁。最低系统版本为 Windows 10 `19041`。支持的应用架构为 `x64`、`x86`、`ARM64`，不再提供 ARM32。

在本目录运行 PowerShell：

```powershell
# 不依赖 Windows UI 的 .NET 10 回归测试（Windows / Linux / macOS）
./scripts/check.ps1 -CoreOnly -Configuration Release

# 回归测试 + x64 WinUI 3 调试构建
./scripts/check.ps1 -Configuration Debug

# 回归测试 + x64 Native AOT 编译和未签名 MSIX 打包
./scripts/check.ps1 -Configuration Release

# Windows x64：将可移植库原生编译后实际运行
./scripts/check-aot.ps1

# 其他 Windows 架构：完整构建与包架构校验
./scripts/check.ps1 -Configuration Release -Platform x86
./scripts/check.ps1 -Configuration Release -Platform ARM64

# 在可运行目标架构的机器上执行 Native AOT 冒烟
./scripts/check-aot.ps1 -RuntimeIdentifier win-x86
```

脚本默认锁定依赖还原。修改依赖或 SDK 版本时使用 `-UpdateLock` 并检查 `packages.lock.json`。WinUI XAML 构建使用 Visual Studio 2026 MSBuild；纯 .NET 库和测试使用 `dotnet`。Release 启用 `GenerateAppxPackageOnBuild`，确保 MSIX 包装的是 Native AOT 输出，不能仅将普通 Build 目录打包。开发调试使用自包含 CoreCLR。

CI 位于 `.github/workflows/ci.yml`：仓库与工作流检查、三系统可移植测试、脚本回归、Windows 三架构 Debug / Release 构建，以及对应平台 Native AOT 冒烟。`CI result` 汇总全部任务，日志和未签名包保留 14 天。入口、依赖更新和 GitHub 设置见 [开发与验证指南](docs/development.md)；历史迁移记录见 [现代 .NET 迁移说明](docs/modern-dotnet.md)。

本机交叉编译 ARM64 Release 还需要 Visual Studio 的 `Microsoft.VisualStudio.Component.VC.Tools.ARM64` 组件。`check-aot.ps1 -PublishOnly` 可只生成目标程序，不将未执行的程序计为冒烟通过。不要并行运行共享同一工作目录的不同架构构建；CI 的矩阵任务各自使用独立 checkout。

## 代码边界

计算器解决方案位于 `ncalc/NaturplayCalculator.sln`，下表路径均相对于 `ncalc/`。

| 项目 / 目录 | 职责 |
| --- | --- |
| `NaturplayCalculator.Core/Calculation` | 统一入口（以 NaturplayMath 求值）、结果模型、Ans、角度模式、取消和预算、错误映射；文档查看入口 |
| `NaturplayCalculator.Core/Expressions` | 两种模式共用的解析器、不可变表达式树、规范代码、文本及 TeX 输出协议 |
| `Naturplay.Tex` | 独立 TeX 解析、公式布局、绘图指令、源码定位、光标编辑模型及 SVG 导出；无计算或 Windows 依赖 |
| `NaturplayCalculator.Presentation` | 无 Windows 依赖的公式光标映射，连接计算内核与 TeX 排版；宿主和测试引用同一程序集 |
| `Naturplay.Handwriting` | 手写公式识别包：笔画光栅化、文法约束解码、TexTeller 3 模型（ONNX Runtime，本机运行），见 [手写输入](docs/handwriting.md) |
| `Naturplay.Handwriting.Evaluation` | 手写识别的评测工具与评测资源 |
| `NaturplayCalculator.Desktop` | 两个平台共用的计算器界面：纸面、键台、动效、预计算、菜单与公式编辑（`MainView*.cs`、`Controls`、`InstrumentStyles.xaml`）；`Platforms/Desktop` 是 macOS 的 AppKit 边界 |
| `../math`（NaturplayMath） | 计算引擎：Naturplay／TeX 解析、精确代数与条件、矩阵与统计、认证有效数字、MathJson；见 [math/README.md](math/README.md) |
| `NaturplayCalculator.Core/Model` | 旧版会话导入使用的 double 结果模型；两个应用都不再用它求值或显示，见下方“已知遗留”说明 |
| `NaturplayCalculator.Core/History` | 与 UI 无关的会话和历史记录，以及带版本的显式 JSON 编解码 |
| `NaturplayCalculator.Core/Input` | 插入、删除、输入续算和协议启动表达式解析 |
| `JsonParser` | 使用 Newtonsoft.Json 流式读写的 AOT 兼容适配层，保留树形查看器的数据接口和旧语法 |
| `NaturplayCalculator` | Windows 宿主：WinUI 3 窗口、Acrylic 背景、单实例与 `ncalc:` 激活、MSIX / Native AOT 打包；`Platform` 是与 macOS 同名的 Windows 边界（窗口、系统色、键盘钩子、XAML 公式画布） |
| `NaturplayCalculator.Tests` | 可脱离 Windows UI 运行的 xUnit 回归测试 |

新增计算功能应从 `CalculationEngine` 或 `ContentEvaluator` 进入，数学语义加在 NaturplayMath 中并遵守其测试与覆盖率规则。`CalculationEngine` 用编辑器共用的 `ExpressionParser` 得到输入树、注释和语法错误，再由 NaturplayMath 以同一 Naturplay 语法求出精确值（含条件），数值模式另给出认证的有效数字；结果和步骤再解析为 `ExpressionNode` 供现有 TeX 排版使用。引擎错误映射为本地化消息并保留出错子式的源码位置。公式展示通过 TeX 字符串连接；渲染模块不接触计算树、计算模式或全局设置。

隐式乘法（相邻因子）优先于显式乘除，低于幂：`a/2b` 表示 `a/(2*b)`，`a/2*b` 表示 `(a/2)*b`。这条规则由数值计算、符号计算和输入预览共用；文本结果和复制代码保留必要的分组，避免重新粘贴后改变分母范围。

```csharp
var result = new CalculationEngine().Evaluate("(a+b)c+bc", new CalculationOptions
{
    Mode = CalculationMode.Symbolic,
    UseRadians = true,
    CaptureSteps = true
});
// result.Value.DisplayText: ac+2bc
// result.Value.Code: a*c+2*b*c
// result.Value.Conditions: applicable constraints (also retained for Ans)
```

统一结果访问 `Value`；`Answer` 仅为旧数值调用提供兼容，符号结果调用它会明确报错。扩展运算时在共享语法层登记一次，并在两个运算域中分别实现其数值和精确语义。公式链路为 `ExpressionTexFormatter → TeX → TexParser → TexLayoutEngine → TexFormulaView`；旧的 `MathLayout` 和 `MathElement` 已移除。TeX 的 `{}` 只组织语法，只有显式括号才显示，分数和根式不再添加多余括号。输入、步骤、结果和历史复用此通道。

渲染器参考 KaTeX 的基线 / 字高 / 字深排版、MathJax 的输入和输出分层，以及 MathLive 的光标与选区模型，自行实现数学 TeX 子集，不依赖这些库的运行时。计算器通过源码映射支持直接点击公式编辑，独立的原始 TeX 编辑入口仍由宿主显式开启。协议、支持语法、API 和限制见 [TeX 渲染器设计](docs/tex-renderer.md)。

输入期间使用容错预览预测公式结构：未填的分子、分母、函数参数和矩阵单元格用系统文本选中底色标注；例如 `(2,2,,2` 显示为两行两列矩阵，右下角留空。数学输入不会因暂时不完整或超过原来的 512 字符阈值而回退为原始文本。实际求值仍只读取真实输入；预测不会自动填入数值或更改历史。

输入栏与公式使用系统强调色的插入光标，点击哪一处，哪一处闪烁，另一处常亮；按等号后两处隐藏，再编辑时恢复。两处拥有独立的光标槽位与双向映射：公式槽位保存所在行和位置，分母末尾与整个分式之后即使映射到同一个文本位置，也不会合并。方向键、Home/End 和 Shift 选择按当前热区的槽位工作。

公式槽位按可见原子的插入边界生成。TeX 命令结束空格、数学间距，以及函数名与参数左括号之间的排版缝隙不会增加停靠位置；`sin(...)` 从函数前直接进入参数。位于整个分式之后时输入 π 等新因子，会显式写入乘号，保持它位于分母之外。

公式局部编辑会保护所在容器的括号边界：输入 `)` 越过已有闭括号或退出当前层级，局部新括号不会吞掉外层后缀；省略显示的源码分组仍保留编辑范围。错误输入中的孤立右括号保持可见，预览不会因此给整个表达式添加一层虚构的大括号。

公式编辑保持在被点击的分子、分母、指数、根号内容或矩阵单元格中；例如点击 `(9-6)/9` 的分母后输入 `+1`，得到 `(9-6)/(9+1)`，在整个分式之后输入则得到 `(9-6)/9+1`。原生输入控件编辑局部缓冲区，序列化负责必要的括号，不向 IME 组合文本写入这些括号；切回输入栏则使用普通线性文本编辑。输入栏由独立的 `ExpressionInputBox` 管理，按实际文本位置滚动；缺项底色与真正的文本选区仍使用系统选中色。公式列表保留独立 hover 和结果预览的自动强调，用户点击不再切换选中行；自动结果底色采用主题强调色的 18% 透明度。

公式按 Cambria Math 的实际字形绘制边界排版，而非逐个 TextBlock 的整行高度，避免把段落行距重复计入分数和根号。斜体的左右伸出及下伸部分纳入字形边界和光标定位，光标不压在 `g` 等字母上。结构旁边的光标覆盖相邻分式、根式、上下标或矩阵的完整高度；进入分子、分母、上标或单元格后恢复局部高度。

不要在 UI 线程直接调用求值器，也不要把 UI 对象、全局 `Ans` 或可变表达式树共享给计算任务。历史只保存数据，步骤使用独立快照。

## 已修复的行为

- 数字读取、显示、JSON 和历史序列化使用固定区域格式；系统语言不会将 `1.5 + 2.5` 算成 `40`。
- 极小数不再被统一截断为零；`10^-16 * 10^16 = 1`，纯虚数和科学计数法可以正常计算。
- 幂运算按右结合计算，支持复数负整数、分数和复数指数的主值；矩阵指数必须是整数。矩阵求逆和行列式使用主元消元。
- 修复双阶乘、排列组合边界、单个数的方差，以及大数 / 极小数统计中间值的溢出和下溢。
- 阶乘、表达式深度、矩阵尺寸和计算量都有边界；取消计算和编辑输入后，旧任务不能覆盖新结果。
- 历史同时保存结果、原始 Ans 和角度模式。草稿是否已计算及其结果单独保存，不再依据“输入文字相同”猜测结果。
- JSON 的反斜杠、控制字符和 Unicode 往返不丢失；XML 禁用 DTD 和外部实体，并限制树形节点及属性数量。
- 修复 Delete / Backspace 边界、选区替换、计算结束后的输入续算，以及 `Ans` 被彩蛋命令截获的问题。
- `ncalc://1/2` 保留完整表达式；推荐使用 `ncalc://calculate?expression=1%2B2`。应用已打开时也会处理新的协议激活。
- 弹窗不会叠开；导出、打开和平台异步失败会在纸面提示并写入诊断日志。

## 数值与资源边界

两种模式都由 NaturplayMath 精确求值；数值模式显示 15 位认证有效数字（两端舍入一致才输出，四舍五入，过大或过小时用科学计数法），不再显示双精度舍入误差，例如 `sin(30°)` 为 `0.5`。复数常数取主值（如 `ln(-1)=iπ`）；含变量的实函数保留实定义域条件；实数奇次方根保留实根。矩阵秩用精确消元，无法证明的枢轴报错而不猜测。复数方差和协方差采用共轭定义。

数学表达式最多 4096 个字符、48 层括号、32×32 矩阵。精确结果的整数最多 65536 位二进制、展开多项式最多 1024 项，更大的整数幂保留为精确幂（如 `2^1000000000`）而不展开；结果代码最多 16384 个字符，表达式树深度最多 128 层。默认每次计算预算为 2 秒；`MaxOperations` 按引擎检查点放大 16 倍；UI 步骤最多 32 个快照，并限制自然排版长度和总渲染量。JSON / XML 最多 256 KiB 字符、64 层、约 2048 个展示节点。超过边界会给出错误，不在 UI 线程继续长时间求值。

## 历史迁移与恢复

新会话位于应用的 `LocalFolder/calculator-session-v3.json`（文件名沿用，内容为版本 4：每个结果保存计算模式和 NaturplayMath 的精确值 JSON，数值显示由精确值重新认证生成）。写入使用临时文件替换，保留上一次有效文件 `calculator-session-v3.backup.json`。主文件读取失败会尝试备份；损坏原文件在后续写入前另行保留，不直接丢弃。

启动时依次尝试 v3 主文件、v3 备份、v2 主文件和 v2 备份；文件内容可以是版本 2、3 或 4。版本 2、3 中的双精度结果按最短往返十进制表示导入为精确值，符号结果按代码重新精确求值，条件文本解析为结构化条件；不引用 Ans。v2 文件保持原样，后续写入版本 4。

旧 `LocalSettings` 的 `laststr`、`htyn`、`htyN` 会导入，旧键保留。旧记录没有保存结果或 Ans 上下文，因此显示提示，并且不会在启动或浏览时自动重新计算。按等号才会使用当前上下文计算。历史保留最近 100 条，并限制表达式总长度为 256 KiB 字符。

## 已知遗留

Windows 版原有的界面、运算流程与运算表示（`MainPage`、`NatureModel`、SVG 键面、全局 `Settings.Ans`、`CalculationPresentation`、`DisplayToolsState` 与 `Naturplay.Tex.WinUI`）已移除，两个应用只经由 `CalculatorWorkspace` 与 NaturplayMath 计算。`NaturplayCalculator.Core/Model` 中旧的 `Element`／`InputString`／`MathValue` double 模型仍保留：版本 2、3 会话的导入和部分回归测试经由它读取旧双精度结果，应用本身不再用它求值或显示，后续可连同这些测试迁移到精确值后删除。

## 签名与发布

普通构建默认不签名，不依赖本机证书。发布时从外部证书存储或独立发布环境提供签名材料，禁止将 PFX / P12 放入源码。

发布前完成 [Windows 界面与数据恢复验收](docs/verification.md)，并按 [开发与发布流程](docs/development.md) 签名和验证安装包。

## 许可证

本项目使用 [GNU GPL v3](LICENSE)。
