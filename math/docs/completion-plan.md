# 需求对照与交付范围

需求来源是计算器应用 `NaturplayCalculator.Core` 的输入语法、FunctionCatalog、NumericDomain、SymbolicDomain、组合数、统计与矩阵操作，以及以 TeX 作为第二种输入语法的要求。首要目标是成为应用的运算引擎，第二目标是为后续 CAS 保留结构。优先保证准确度，再追求性能。

| 需求 | 实现与验收 |
| --- | --- |
| Naturplay 语法 | 移植应用的词法与优先级：单字母连乘、`a/2b`、省略括号的函数、`√ ρ ☺`、`(a,b,,c,d)`、`(2,)`、`^T`、`[注释]`、`×÷−`、`E( ) D( )`；新增 `exp log det floor ceil re im arg conj` |
| TeX 语法 | 应用输出的全部 TeX 形式与标准数学 TeX；与 Naturplay 写法逐项对照同值；不支持的命令报 UnsupportedNotation |
| 精确结果 | 规范 Scalar／MathValue：合并、约分、单变量 GCD、根式与 `i` 分母有理化；与应用符号模式的示例结果逐项对照 |
| 定义域 | 常数取复数主值，含变量的实函数保留实定义域条件；约去后条件仍在；Ans 与变量携带条件 |
| 数值结果 | 认证有效数字、四舍五入、普通／科学计数法；复数分部认证；不能证明时报 InsufficientPrecision |
| 运算规模 | ExactBitLimit、TermLimit、矩阵尺寸与输入限制；大整数幂保留为精确幂；超限报 CalculationLimit |
| 矩阵 | `A±cI`、1×1 退化、分数消元求行列式／逆／秩、Berkowitz 符号行列式与伴随矩阵、整数幂；`Abs(矩阵)` 为行列式 |
| 统计 | `E D Cov rho`；复数采用共轭定义（与应用的非共轭约定不同，数学上更准确） |
| 错误 | `MathException` 与 `MathErrorCode`，带出错子式的源码区间；不泄漏裸 BCL 异常 |
| 展示 | 显示文本、可重新解析的 Naturplay 代码、TeX；三种写法往返同值；整式快照步骤 |
| 存储 | `MathJson.Serialize(MathValue)`：Naturplay 代码 + 结构化条件，重新解析得到同一值 |
| 异步与进度 | EvaluateAsync、变量快照、取消、一个任务 ID 的阶段进度 |
| 任意精度内核 | 百万位 `ln(sin(1))` 与 MPFR 逐位一致（见 verification.md），任意进制输出 |

与原应用有意不同的语义：`ln(-1)`、`arcsin(2)` 等常数取复数主值（原应用报错）；复数方差与协方差取共轭；`2/3` 等数值结果按认证有效数字四舍五入，不再显示 double 的舍入误差（例如 `sin(30°)` 为 `0.5`、`(1+1/10⁶)^10⁶` 为 `2.71828046931938`，原应用给出 `0.49999999999999994` 和 `2.7182804690957534`）。

“任意初等形式”指可组合的初等运算，并对已认证的结果提供任意请求精度；不等于完整 CAS，也不保证对任意等式、分支、奇点在有限时间内判定。非初等特殊函数、符号积分和方程求解不在此目标内。

应用接入已完成：`CalculationValue` 以 MathValue 为值（数值结果另有认证小数与 double 视图），Ans 与历史存精确值（会话版本 4，内含 MathJson），可导入版本 2、3；引擎错误映射为应用的本地化消息并保留源码区间。仍待改进：编辑器预览与引擎各自解析同一 Naturplay 文本（对照测试一致，但不是同一棵树）；超长结果展示；WinUI 宿主需在 Windows 上完成构建与界面验收。

[架构](architecture.md) · [误差保证](accuracy.md) · [验收记录](verification.md)
