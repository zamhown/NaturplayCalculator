namespace NaturplayMath.Text;

/// <summary>Calculator function names (case-insensitive) and their canonical spelling.</summary>
internal static class FunctionCatalog
{
    private static readonly Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["sqrt"] = "sqrt", ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan",
        ["sinrad"] = "sinrad", ["cosrad"] = "cosrad", ["tanrad"] = "tanrad",
        ["arcsinrad"] = "arcsinrad", ["arccosrad"] = "arccosrad", ["arctanrad"] = "arctanrad",
        ["arcsin"] = "arcsin", ["asin"] = "arcsin", ["arccos"] = "arccos", ["acos"] = "arccos", ["arctan"] = "arctan", ["atan"] = "arctan",
        ["sinh"] = "sinh", ["cosh"] = "cosh", ["tanh"] = "tanh", ["arsh"] = "arsh", ["asinh"] = "arsh", ["arch"] = "arch", ["acosh"] = "arch", ["arth"] = "arth", ["atanh"] = "arth",
        ["abs"] = "Abs", ["ln"] = "ln", ["lg"] = "lg", ["fact"] = "fact", ["dfact"] = "dfact",
        ["Ex"] = "E", ["Dx"] = "D", ["Cov"] = "Cov", ["rho"] = "rho", ["rank"] = "rank",
        ["exp"] = "exp", ["log"] = "log", ["det"] = "det", ["floor"] = "floor", ["ceil"] = "ceil",
        ["re"] = "re", ["im"] = "im", ["arg"] = "arg", ["conj"] = "conj"
    };
    internal static readonly string[] Tokens = names.Keys.OrderByDescending(n => n.Length).ToArray();
    internal static string Canonical(string name) => names[name];
    internal static bool TryCanonical(string name, out string canonical) => names.TryGetValue(name, out canonical!);
}
