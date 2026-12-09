#nullable enable
using System.Collections.Generic;
using System.Linq;

namespace NaturplayCalculator.Presentation;

/// <summary>The operation is an editor command; the face is mathematical notation,
/// never source-code syntax. Paired layers keep each family in the same position.</summary>
public sealed record ScientificKey(string Operation, string Latex, string Help);
public sealed record ScientificKeyPair(ScientificKey First, ScientificKey Second)
{
    public ScientificKey At(bool second) => second ? Second : First;
}

public static class ScientificKeypad
{
    private static ScientificKey K(string op, string face, string help) => new(op, face, help);
    private static ScientificKeyPair P(ScientificKey first, ScientificKey? second = null) => new(first, second ?? first);

    // Row-major triples: trig, logs, hyperbolic, combinatorics, statistics / matrix.
    public static IReadOnlyList<ScientificKeyPair> Functions { get; } = new[]
    {
        P(K("sin", @"\operatorname{sin}", "正弦"), K("asin", @"\operatorname{sin}^{\operatorname{−1}}", "反正弦")),
        P(K("cos", @"\operatorname{cos}", "余弦"), K("acos", @"\operatorname{cos}^{\operatorname{−1}}", "反余弦")),
        P(K("tan", @"\operatorname{tan}", "正切"), K("atan", @"\operatorname{tan}^{\operatorname{−1}}", "反正切")),
        P(K("ln", @"\operatorname{ln}", "自然对数"), K("eˣ", @"e^{\square}", "自然指数")),
        P(K("log", @"\operatorname{log}", "常用对数（以 10 为底）"), K("10ˣ", @"10^{\square}", "以 10 为底的指数")),
        // Bars as the page draws them for an absolute value: rules centred on the operand.
        P(K("abs", @"\left|\square\right|", "绝对值；矩阵的行列式")),
        P(K("sinh", @"\operatorname{sinh}", "双曲正弦"), K("asinh", @"\operatorname{sinh}^{\operatorname{−1}}", "反双曲正弦")),
        P(K("cosh", @"\operatorname{cosh}", "双曲余弦"), K("acosh", @"\operatorname{cosh}^{\operatorname{−1}}", "反双曲余弦")),
        P(K("tanh", @"\operatorname{tanh}", "双曲正切"), K("atanh", @"\operatorname{tanh}^{\operatorname{−1}}", "反双曲正切")),
        P(K("n!", @"\square!", "阶乘"), K("n!!", @"\square!!", "双阶乘")),
        P(K("nPr", @"\operatorname{nPr}", "排列数")),
        P(K("nCr", @"\operatorname{nCr}", "组合数")),
        P(K("Ex", @"\bar{x}", "平均数（逗号分隔数据）"), K("Cov", @"\operatorname{Cov}", "协方差（双逗号分隔两组数据）")),
        P(K("Dx", @"\sigma^{2}", "总体方差（逗号分隔数据）"), K("rho", @"\rho", "相关系数（双逗号分隔两组数据）")),
        P(K("matrix", @"\begin{pmatrix}\square&\cdots\\\vdots&\square\end{pmatrix}", "插入矩阵（自定行数与列数）"), K("^T", "A^{T}", "矩阵转置"))
    };

    // Row-major pairs, kept on the operator side in both orientations.
    public static IReadOnlyList<ScientificKeyPair> Templates { get; } = new[]
    {
        P(K("fraction", @"\frac{\square}{\square}", "分数模板（分子／分母）")),
        P(K("√", @"\sqrt{\square}", "平方根"), K("yroot", @"\sqrt[\square]{\square}", "n 次根（先输入被开方数）")),
        P(K("xʸ", @"\square^{\square}", "乘方（输入指数）")),
        P(K("x²", @"\square^{2}", "平方"), K("1/x", @"\square^{-1}", "倒数；矩阵的逆")),
        P(K("%", @"\%", "百分数（除以 100）")),
        P(K("Ans", @"\operatorname{Ans}", "上一次计算的答案"))
    };

    /// <summary>Encloses the whole row, or the selection, as one operand: the next postfix,
    /// power, fraction or arithmetic key then applies to all of it.</summary>
    public static ScientificKey Group { get; } = K("group", @"\left(\square\right)", "把这一行（或选中的部分）括成一个整体，下一步运算作用于整体");

    public static IReadOnlyList<ScientificKey> Extra { get; } = new[]
    {
        K("mod", @"\operatorname{mod}", "取余数"), K("rank", @"\operatorname{rank}", "矩阵的秩")
    };

    public static IReadOnlyList<ScientificKey> All { get; } = Functions.Concat(Templates)
        .SelectMany(pair => new[] { pair.First, pair.Second }).Concat(Extra)
        .DistinctBy(key => key.Operation).ToArray();
}
