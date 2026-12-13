# NaturplayMath

基于 .NET 10 和 BigInteger 的精确符号／任意精度计算库。输入数字、整数、分数和表达式保持精确；仅在需要数值输出时生成带严格上下界的区间。显示位数和进制不会改变后续计算使用的原值。

已实际生成 `ln(sin(1))` 小数点后 **1,000,000 位**，并与独立 MPFR 定向舍入结果逐位核对一致。实测记录及复现方式见 [精度与性能验收](docs/verification.md)。百万位是已验证案例，不是精度上限。

## 使用

引用 [NaturplayMath.csproj](src/NaturplayMath/NaturplayMath.csproj)。数学库没有第三方运行时依赖。

`MathEngine` 是面向计算器的入口：解析 Naturplay 或 TeX 输入，精确求值为 `MathValue`（标量或矩阵，连同成立条件），在数值模式下再给出认证的有效数字。

~~~csharp
using NaturplayMath.Calculation;
using NaturplayMath.Text;

var symbolic = new EvaluationOptions { Mode = CalculationMode.Symbolic };
MathEngine.Evaluate("(a+b)c+bc", symbolic).Text;          // ac+2bc
var cancelled = MathEngine.Evaluate("(x^2-1)/(x-1)", symbolic);
(cancelled.Text, cancelled.Conditions[0]);                 // x+1, x-1 ≠ 0
MathEngine.Evaluate(@"\frac{1}{2}+\begin{vmatrix}1&2\\3&4\end{vmatrix}",
    symbolic with { Syntax = InputSyntax.Tex }).Tex;       // -\frac{3}{2}

// 数值模式：精确值 + 每一位都经区间两端舍入一致性证明的有效数字。
var numeric = MathEngine.Evaluate("(1+1/1000000)^1000000", new() { Format = new(20) });
numeric.Text;                                              // 2.7182804693193768838
// Ans 保存精确值及其条件，而不是显示出来的小数。
MathEngine.Evaluate("Ans^2", new() { PreviousAnswer = MathEngine.Evaluate("sqrt(8)", symbolic).Value }).Text; // 8
~~~

`EvaluationOptions` 设置输入语法、计算模式（`Symbolic` 保留未赋值的单字母实变量；`Numeric` 要求所有变量有值）、角度单位、`Ans`、变量、步骤数量、`NumericFormat` 和输入限制。`MathResult` 提供精确 `Value`、数值模式下的 `Approximation`、`Text`（显示文本）、`Code`（可重新解析的 Naturplay 代码）、`Tex`、条件、注释和整式快照步骤。`EvaluateAsync` 在后台线程计算，并在启动前快照变量字典。`MathEngine.Approximate` 对已有精确值重新生成认证小数。

进阶接口 `CalculationEngine.Calculate`、`CalculateComplex` 及异步方法继续提供规范表达式 `Expression` / `ComplexExpression` 的实／复数求值、任意进制和定位数显示，与计算器入口共用认证内核。

## 计算与符号能力

| 范围 | 内容 |
| --- | --- |
| 精确数值 | BigInteger、规范 Rational、精确有限小数和科学计数法；超出 `ExactBitLimit` 的整数幂保存为精确幂（如 `2^1000000000`），不展开数字 |
| 精确代数 | 展开的分子／本原分母规范形式：合并同类项、约去公因式和单变量多项式 GCD、根式与 `i` 分母有理化、`√a·√b=√(ab)`、`√(x²)=Abs(x)`；结构相等即规范形式相等 |
| 基本运算 | `+ - * / ^`、`x yroot n`（奇次为实根）、`√`、`sqrt`、`mod`、`nCr`、`nPr`、`!`、`!!`、`^T` |
| 初等函数 | `sin cos tan`（以及 `sinrad` 等）与反函数、`sinh cosh tanh arsh arch arth`、`ln lg log exp`、`Abs floor ceil` |
| 复数 | `i`、`re im conj arg`；常数取主值（`ln(-1)=iπ`、`arcsin(2)` 为复数），`e^(rπi)` 的特殊角精确化简 |
| 定义域 | 含变量的实函数记录条件：`ln(x)` 要求 `x > 0`，`arccos(x)` 要求 `-1 ≤ x ≤ 1`，`tan(x)` 要求 `cos(x) ≠ 0`，分母要求非零；约去后条件仍保留 |
| 矩阵 | `(a,b,,c,d)`；方阵 `A±c` 表示 `A±cI`；1×1 乘积退化为标量；精确行列式、逆、秩、整数幂；`Abs(矩阵)` 与 `det` 为行列式 |
| 统计 | `E D Cov rho ρ`；协方差对第二行取共轭，复数方差为模平方的均值 |
| 存储 | `MathJson.Serialize(MathValue)`：可重新解析的 Naturplay 代码加结构化条件；另有表达式、复数和区间的 MathJson |

求值以精确值为准：有理数矩阵使用 O(n³) 的分数消元，含符号的行列式使用无除法的 Berkowitz 递推，不产生虚假的枢轴条件。`0^0=1`；`0` 的负数次幂、奇异矩阵求逆、`tan(π/2)` 报错。不能证明的数学事实保留为结构（例如 `rank` 的符号参数），不以小数近似代替证明。

## 解析与进制

**Naturplay 语法**与计算器一致：单字母变量，隐式乘法（优先级高于显式乘除，`a/2b` 为 `a/(2b)`），省略括号的函数（`sin30`），`√`、`ρ`、`☺`（Ans），`(1,2,,3,4)` 矩阵和 `(2,)` 单元素矩阵，`^T` 转置，`[注释]`，`×÷−`。新增 `exp log det floor ceil re im arg conj`；`log(x,b)` 以 b 为底。原应用里数学上不准确的写法不再沿用。

**TeX 语法**接受计算器输出的全部形式和标准数学 TeX：`\frac`、`\sqrt[n]`、`^{}`、`\left…\right`、`|x|`、`\lfloor`、`\lceil`、`pmatrix/bmatrix/vmatrix`、`\binom`、`\mathrm{C}_{n}^{k}`、`\times \cdot \div \bmod`、`\sin^2 x`、`\sin^{-1} x`、`\log_{b}`、`\operatorname{…}`、希腊字母和 `\text{注释}`。无括号的函数参数延伸到后续隐式乘积，并在下一个函数处结束（`\sin 2x\cos x`）。不支持的命令报 `UnsupportedNotation`。

两种语法得到同一种 `SyntaxNode` 树，节点带源码区间；错误异常带错误码和出错子式的区间。角度单位在求值时把 `sin` 等的参数转换为 `x·π/180`，结果中的三角函数一律以弧度固定，换算不依赖之后的界面设置。

底层 `ExpressionParser` 使用规范语法（显式函数括号、多字母变量），支持 2–36 进制和 `[十进制数码]` 表示的任意 BigInteger 进制。`NumberParser.Parse` 和 `NumberFormat` 接受相同规则；改变进制不改变数学值。

## 认证、异步与资源

内部使用 BigInteger 二进制定点区间和向外舍入。π 使用 Chudnovsky 二分求和；三角／指数函数使用参数归约和分块二分求和；对数使用有误差界的 AGM；反正切使用逐步增精度的迭代和残差界。推导与来源见 [算法与误差界](docs/accuracy.md)。

`Approximate(p, radix)` 返回宽度不大于 `radix^-p` 的区间；`ApproximationOptions` 也接受任意正 Rational 绝对误差目标。`Calculate` 会继续细化，直到区间两端在目标显示格式下产生相同结果。初始保护位只是性能估计，不能替代最终误差检查。

一次计算共用任务 ID、取消、预算和进度。进度提供阶段、当前算法真实工作量、工作位数、检查点数量和耗时；总工作量未知时 `TotalWork` 为空，不虚构整体百分比。并发调用各自隔离。`WriteAsync` 分块写出已认证结果，不提前泄露可能因进位而改变的未确认前缀。

`NumericFormat` 设置有效数字、舍入方式（默认四舍五入）和普通／科学计数法的指数范围；复数的实部、虚部分别认证，虚部只有被证明小于显示分辨率时才显示为 0 并标记 `IsApproximate`。`MathResult.Steps` 是可选、有界的整式快照，与运行进度独立。显示文本不是存储协议：历史与 Ans 保存精确 `MathValue`，复制使用 `Code` 或 MathJson。

数学数据不使用 float、double 或 decimal。机器整数仅用于索引、容器长度、显示位数和资源策略等控制信息。可用精度仍受时间、内存和 .NET 容器容量约束；取消会在算法检查点响应，不能中断正在执行的一次 BigInteger 原子运算。默认 `MaxRefinements=16` 可配置。

`ComputationContext` 还限制精确结果规模：`ExactBitLimit`（默认 65536 位）和 `TermLimit`（默认 1024 项）。超过限制的展开报 `CalculationLimit`，大整数幂保留为精确幂；这样 `9^9^9`、`(a+b+…)^20` 不会让后台计算失控。

符号恒等式、零判定和分支边界并非都能自动证明。达到资源策略仍不能认证时抛 `InsufficientPrecisionException`，不会输出猜测值；数值秩用精确消元，枢轴必须由区间证明非零。所有异常都是带 `MathErrorCode` 的 `MathException`，不向调用方泄漏裸 BCL 异常。此库提供计算器所需的精确求值与有限符号化简，不承诺完整 CAS、自动证明任意恒等式、积分或求解任意方程。

## 结构与验证

~~~text
src/
  NaturplayMath.Core/       BigInteger 分数、区间、整数与组合数算法、计算会话
  NaturplayMath.Symbolics/  规范 Scalar／MathValue 代数、条件、矩阵与统计；实／复表达式
  NaturplayMath.Numerics/   定点区间、高精度函数、认证求值、异步数值 API
  NaturplayMath/            Naturplay／TeX 解析、MathEngine、展示与认证小数、序列化
~~~

依赖保持 Core ← Symbolics ← Numerics，入口引用三个模块。规范形式由原子、单项式、多项式和有理函数组成，原子集合是开放的，为后续 CAS（模式匹配、假设、求导）预留扩展点。详见 [架构](docs/architecture.md)、[需求对照](docs/completion-plan.md) 和 [示例](samples/NaturplayMath.Demo/Program.cs)。计算器应用（`ncalc/`）已以此库为计算引擎：`NaturplayCalculator.Core` 的 `CalculationEngine` 调用 `MathEngine`，结果、Ans 和历史保存精确 MathValue；应用编辑器仍用自己的解析器生成输入树、预览和光标映射。

~~~powershell
dotnet restore math/NaturplayMath.sln --locked-mode
dotnet test math/NaturplayMath.sln --no-restore -c Release --blame-hang-timeout 2m
./math/tools/test-coverage.ps1
dotnet run --project math/samples/NaturplayMath.Demo/NaturplayMath.Demo.csproj --no-restore -c Release
~~~

测试覆盖计算器语义（与原应用结果对照）、两种语法的等价性、展示文本／代码／TeX 的往返、定义域、初等函数与 System.Numerics.Complex 的独立参考、复数分支、矩阵与统计、规模限制、进制往返、取消、进度和并发。覆盖率脚本要求全部测试通过，四个生产程序集的行覆盖率与分支覆盖率均精确达到 100%，报告写入 `artifacts/math-coverage/`；`-MeasureOnly` 仅用于开发时测量缺口。普通 CI 在 Windows、Linux、macOS 上运行同一检查；百万位验收由独立 benchmark 和 MPFR 参考校验完成。
