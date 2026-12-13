#nullable enable
using System.Collections.Generic;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Presentation;

/// <summary>Engine messages in the calculator's interface language. Both desktop
/// hosts install them before the first calculation.</summary>
public static class CalculatorMessages
{
    public static IReadOnlyDictionary<string, string> Chinese { get; } = new Dictionary<string, string>
    {
        ["calculation_limit"] = "表达式超过计算限制，请简化后重试。",
        ["integer_required"] = "此运算要求参数为支持范围内的整数。",
        ["non_finite"] = "结果未定义或超出支持的数值范围。",
        ["division_by_zero"] = "除数不能为零。",
        ["invalid_expression"] = "表达式不完整或无效。",
        ["unbound_variable"] = "变量 {0} 没有数值。含变量的表达式请切换到符号计算进行化简。",
        ["matrix_not_square"] = "此运算需要方阵。",
        ["matrix_dimension_mismatch"] = "两个矩阵的行数和列数必须相同。",
        ["matrix_product_mismatch"] = "左矩阵的列数必须等于右矩阵的行数。",
        ["singular_matrix"] = "该矩阵不可逆。",
        ["division_by_matrix"] = "不支持除以矩阵。",
        ["matrix_division"] = "不支持两个矩阵相除。",
        ["invalid_matrix_exponent"] = "矩阵乘方的指数必须是已知整数。",
        ["matrix_not_supported"] = "此运算不接受矩阵。",
        ["invalid_statistics_data"] = "统计数据无效。",
        ["real_required"] = "此运算要求实数。"
    };

    public static void Configure() => CalculationResources.Configure(new Dictionary<string, string>(Chinese));
}
