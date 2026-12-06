using System.Numerics;
using NaturplayMath.Numbers;
namespace NaturplayMath.Symbolics;

internal enum AtomKind { Number, Symbol, Pi, E, Imaginary, Radical, Function }

/// <summary>
/// An irreducible factor. Symbols are real. A number atom keeps an exact power too large to expand;
/// a radical is the square root of a squarefree integer. Functions use principal branches; a real-domain
/// condition recorded for a symbolic argument restricts that branch to the real function.
/// </summary>
internal sealed class Atom
{
    internal AtomKind Kind { get; }
    internal string Name { get; }
    internal Rational Base { get; }
    internal BigInteger Radicand { get; }
    internal IReadOnlyList<MathValue> Arguments { get; }
    internal string Key { get; }
    private Atom(AtomKind kind, string name, Rational number, BigInteger radicand, MathValue[] arguments, string key)
    { Kind = kind; Name = name; Base = number; Radicand = radicand; Arguments = Array.AsReadOnly(arguments); Key = key; }
    internal static readonly Atom Pi = new(AtomKind.Pi, "π", default, default, [], "π");
    internal static readonly Atom E = new(AtomKind.E, "e", default, default, [], "e");
    internal static readonly Atom I = new(AtomKind.Imaginary, "i", default, default, [], "i");
    internal static Atom Symbol(string name) => new(AtomKind.Symbol, name, default, default, [], "s:" + name);
    internal static Atom Number(Rational value) => new(AtomKind.Number, "", value, default, [], "n:" + value);
    internal static Atom Radical(BigInteger radicand) => new(AtomKind.Radical, "", default, radicand, [], "r:" + radicand);
    internal static Atom Function(string name, params MathValue[] arguments)
        => new(AtomKind.Function, name, default, default, arguments, "f:" + name + "(" + string.Join(";", arguments.Select(a => a.Key)) + ")");
    internal Scalar Argument(int index = 0) => Arguments[index].Scalar;
    /// <summary>Real for every real value of the free symbols, given the conditions recorded with the function.</summary>
    internal bool IsReal => Kind != AtomKind.Imaginary && (Kind != AtomKind.Function || Name switch
    {
        "abs" or "floor" or "ceil" or "fact" or "dfact" or "ncr" or "npr" or "mod" or "rank" or "re" or "im" or "arg" => true,
        "sqrt" or "conj" => false,
        "root" => Argument().IsRealValued,
        "pow" => Argument().IsPositiveConstant && Argument(1).IsRealValued,
        // Real-domain conditions are recorded only for symbolic arguments; constants keep principal values.
        "ln" or "lg" or "asin" or "acos" or "acosh" or "atanh" => RealDomain(Argument()),
        "log" => RealDomain(Argument()) && (Argument(1).IsPositiveConstant || RealDomain(Argument(1))),
        _ => Arguments.All(a => a.Scalar.IsRealValued)
    });
    private static bool RealDomain(Scalar argument) => argument.IsRealValued && !argument.IsConstant;
    /// <summary>Positive for every admissible value; such factors leave absolute values and square roots unchanged.</summary>
    internal bool IsPositive => Kind is AtomKind.Pi or AtomKind.E or AtomKind.Number or AtomKind.Radical;
}
