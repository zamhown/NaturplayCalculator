# NaturplayMath 架构

## 值、精度和任务分离

~~~mermaid
flowchart LR
    Input[Naturplay / TeX 文本] --> Syntax[带源码区间的 SyntaxNode]
    Syntax --> Exact[规范 MathValue：标量 / 矩阵 + 条件]
    Exact --> Kernel[BigInteger 定点复区间求值]
    Kernel --> Certify[检查最终误差界]
    Certify --> Format[两端舍入一致的显示]
    Certify -->|不足| Kernel
    Exact --> Store[无损 JSON]
~~~

有限小数保存成精确分数，循环小数保存为分子／分母，无理数保留符号。近似结果是独立区间类型，不会隐式替代精确输入。格式、角度、取消和资源预算不属于数学值的身份。

## 模块与依赖

| 项目 | 负责的内容 | 项目依赖 |
| --- | --- | --- |
| Core | Rational、RealInterval、整数／组合数算法、计算会话、基础异常 | 无 |
| Symbolics | 规范 Scalar／MathValue 代数、Condition、计算器函数与矩阵／统计语义；规范实／复表达式与显式变换 | Core |
| Numerics | BinaryInterval、初等函数内核、误差目标、认证求值、异步数值入口 | Core、Symbolics |
| NaturplayMath | Naturplay／TeX 解析、MathEngine、展示（文本／代码／TeX）、认证有效数字、JSON；实／复数进阶入口 | 三个数学模块 |

四个编译单元协同维护。使用方通常只引用入口项目；单纯分数算术可只引用 Core。通过项目依赖和测试防止反向引用。受控的 InternalsVisibleTo 允许下游访问不可变节点和共享会话，不公开任意构造非法 AST 的入口。

### 精确层

Rational 是不可变的 BigInteger 分子／正分母，始终约分，默认值为零。IntegerMath 提供整数幂、平方根／一般根的向下整数结果、GCD、LCM；Combinatorics 使用乘积树计算阶乘、双阶乘、排列组合。数学指数、根次数和进制均使用 BigInteger。

RealInterval 保存精确分数端点。误差传播支持四则、绝对值和整数幂；重叠区间的大小关系为 Undetermined。仅相同点区间能证明相等。

### 符号层

计算器值是 `MathValue`：一个 `Scalar` 或 `Scalar` 矩阵，加上不可变的 `Condition` 集合。`Scalar` 是复数域上的规范形式：分子为展开的多项式，分母为本原多项式且首项系数为正；单项式由排序的原子与机器整数次幂组成，系数是 Rational。原子包括有理数精确幂、无平方因子的根式、`π`、`e`、`i`、实变量和函数调用（参数本身是 MathValue）。规范化在乘法中应用 `i²=-1`、`√a·√b=√(ab)`、`√P²=P` 和实值 `|v|²=v²`；除法约去公共单项式、做精确多项式除法、对单变量情形约去多项式 GCD，并有理化单项根式分母和共轭积为常数的二项式分母。规范形式相同即结构相等，`Key` 只用于内部哈希。

函数语义由 ValueAlgebra 集中实现：常数取复数主值，含变量的实函数记录实定义域条件（用户选定的“常数主值、变量实函数”）；奇次 `yroot` 对实参数是实根；三角特殊角（π/12 的整数倍）、反三角特值、`e^(rπi)`、`ln(e^x)`、`sin(arcsin x)` 等精确化简。矩阵乘积、`A±cI`、1×1 乘积退化、`Abs(矩阵)` 为行列式、共轭统计也在这里。Gaussian 有理数矩阵用分数消元，含符号的行列式和伴随矩阵用 Berkowitz 递推，因此只产生真实的 `det ≠ 0` 条件。`ExactBitLimit` 和 `TermLimit` 在运算前估计结果规模，超限时报 CalculationLimit 或把大整数幂保留为精确原子。

Condition 有 NonZero、Range、NonNegativeInteger、DoubleFactorialDomain 和 Integer。可由精确有理值判定的条件立即判定，违反时报对应错误码；含变量的条件随值保存。`s ≠ 0` 与 `-s ≠ 0` 合并为同一条件，单项式的非零条件拆为各因子非零。常数条件在入口层用认证区间判定，无法判定的保留。

规范实表达式 `Expression` / `ComplexExpression` 继续服务进阶实／复数入口和任意进制输出。Expression 包含不可变根节点和单独保留的定义域条件。工厂自动合并常量、同类项和幂，化简根式、常见三角特值与恒等式。默认不展开所有乘积，以免表达式规模指数增长。

显式 Expand 展开乘积与正整数幂；Cancel(variable) 对 Q(variable) 中的有理函数做多项式 GCD 约分，并保留原定义域；SimplifyRadicals 提取平方因子，试除因子最多到 1000 后做精确平方检查，未分解的部分保持符号。所有变换接受计算预算。Head、Arguments、SymbolName、ConstantValue、IntegerExponent 和 FreeSymbols 提供只读检查；FreeSymbols 包含仅存在于定义域中的变量。

默认紧凑表示与显式定向变换参考 [SymPy 的工程建议](https://docs.sympy.org/latest/explanation/best-practices.html#avoid-simplify)。当前尚未实现通用模式匹配、用户假设推理、求导、积分、方程求解或多变量多项式 GCD；开放项结构与重写入口用于后续扩展，不将它们标记为已完成 CAS 能力。

条件有 NonZero、Nonnegative、Positive、Defined。Defined 用于一般幂等需要联合判断多个参数的函数；即使函数项被抵消，仍要验证其定义域。Substitute 同时代入根和条件，重新化简，替换值携带的条件也会传播。JSON 读取重新构造内在条件，不能通过删掉保存的 conditions 绕过定义域。

ComplexExpression 用两个实表达式表示笛卡尔坐标，两个分量都携带整个复表达式的定义域。基本算术保持精确；初等函数归约到实数内核、主辐角、主平方根和复幂节点。一般复幂节点单独处理零底数，避免先展开 log 后错误排除零底数、正实指数的合法幂值。

统计使用精确累加，不因巨大偏移丢失方差。协方差对第二行取共轭，方差因此是模平方的均值，与 [NumPy 的复数方差定义](https://numpy.org/doc/stable/reference/generated/numpy.var.html) 相同，不沿用旧应用的非共轭复矩约定。

结构相等不等于任意数学等价。内部规范键目前是字符串，极大型符号树会有额外内存开销；后续可在不更改公共数值语义的情况下换成节点索引。

### 数值层

每次求值建立本地 BinaryKernel 和节点缓存。BinaryInterval 的端点是 BigInteger，统一解释为端点除以 2^p；乘除和开方向外舍入。公开结果只在最终转换为 Rational 端点，没有在每个 Taylor 项上累积巨大分母。

流程是精确代入／化简 → 检查所有定义域 → 自底向上区间求值 → 检查最终宽度。精确有理常量直接返回点区间。失败时依据实际宽度、输入分辨率、三角归约的位数损失提高工作精度；初始位数估计只影响速度。

对数采用 AGM；π、sin/cos/exp 使用二分求和及参数归约；atan 采用逐步提高精度的 Newton 候选和残差认证。具体误差推导见 [accuracy.md](accuracy.md)。一般幂、根、反函数和复函数复用这些认证内核。

### 入口层

MathEngine.Parse 建立 MathDocument，保存源文本、语法、SyntaxNode 树和注释。Naturplay 解析器移植计算器的词法与优先级；TeX 解析器读取同一棵树的标准 TeX 形式。两者都先检查长度、括号深度和矩阵尺寸。

MathEngine.Evaluate 在同一个计算会话内遍历语法树。角度模式下 `sin` 等的参数乘以精确的 π/180，反函数结果再换回角度；`Ans` 和变量绑定精确值及其条件；数值模式拒绝未赋值的符号。异常沿树向上冒泡时由最内层节点附加源码区间（除法指向分母，函数指向参数）。可选步骤在每次规约后记录整式快照：已求值子树显示为其值，数值模式显示认证小数，无法认证的中间值保持精确形式。

展示层把规范形式转成展示树，再写成三种文本：可重新解析的 Naturplay 代码（显式 `*`）、显示文本（安全时省略乘号，避免字母拼成函数名）和 TeX。测试要求三种写法都解析回同一个值。Approximator 在区间求值上循环细化，直到上下界舍入到同样的有效数字；复数两部分独立认证。

ExpressionParser 共用一套词法／优先级逻辑，通过实数和复数运算域构造相应表达式。输入字面量不读取显示精度。弧度／角度转换使用精确 π 和 180，显式 rad 函数绕过角度设置。

NumberParser 和 NumberFormatter 采用分治进制转换。2–36 进制使用常规字母数字，更大进制使用 `[十进制数码]`，以支持任意 BigInteger 进制。IntervalFormatter 先比较两个端点舍入后的整数单位，相同后只做一次输出转换。

CalculationEngine 协调完整流程。在同一内部会话内进行解析、代入、求值、显示和必要的再次细化；Completed 只在最终文本获得认证后发出。返回精确表达式以支持更换精度和进制。异步 API 使用 Task.Run 执行 CPU 工作，快照变量字典并链接取消令牌。

ComputationContext 可重复使用且默认每次调用独立；内部 bound copy 只在当前同步任务内共享 ComputationSession。进度为实际阶段、局部工作量、工作位数、检查点和耗时。同步回调需保持轻量，UI 可以传入 Progress<T>。

MathJson 用版本化对象存储 MathValue（Naturplay 代码与结构化条件）、表达式、复数和区间；数学整数编码为十进制字符串。当前 JSON 结构深度上限为 256，属于协议资源限制。显示文本不是存储协议，不能重新解析展示文本来恢复条件。

## 明确边界

- 数学值不使用 float、double、decimal；int 等只用于容器、索引和资源策略。
- 精度没有人为数字上限，但受内存、时间和运行时容器上限约束。单次 BigInteger 操作不能被中途取消。
- 不保证任意符号等式、奇点和分支边界都能在有限资源内判定。区间无法认证时返回异常，不返回猜测数字。
- 分块输出面向已认证文本，目前不是无缓存的逐位生成器。
- 计算器应用通过 `CalculationEngine` 使用此引擎：精确 MathValue 作为结果、Ans 和历史的值，数值显示为认证小数；输入树、预览、光标映射和结果的 TeX 排版仍由应用的 `ExpressionNode` 完成（结果按 Naturplay 代码重新解析）。WinUI 宿主未在本机构建。

## 扩展与测试

新增计算器函数必须同时覆盖两种语法的解析、精确规则、定义域条件、三种写法的往返、区间算法和独立参考测试。新增数域使用组合关系，不把复数、矩阵塞进 Rational 的继承体系。

[测试](../tests/NaturplayMath.Tests/)验证数学性质与外部契约；[Demo](../samples/NaturplayMath.Demo/)演示公开 API；[Benchmarks](../samples/NaturplayMath.Benchmarks/)负责高精度实际输出；[MPFR 校验工具](../tools/verify-benchmark.py)仅用于独立开发验收，不是库运行依赖。
