using System.Numerics;
using NaturplayMath.Numbers;
using NaturplayMath.Numerics;
using NaturplayMath.Symbolics;
namespace NaturplayMath.Formatting;

/// <summary>Certified significant-digit display. Plain notation is used for decimal exponents in [MinPlainExponent, MaxPlainExponent].</summary>
public sealed record NumericFormat
{
    public int SignificantDigits { get; }
    public RoundingMode Rounding { get; }
    public int MinPlainExponent { get; }
    public int MaxPlainExponent { get; }
    public int MaxRefinements { get; }
    public NumericFormat(int significantDigits = 15, RoundingMode rounding = RoundingMode.NearestAwayFromZero, int minPlainExponent = -5, int maxPlainExponent = 14, int maxRefinements = 24)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(significantDigits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRefinements);
        if (!Enum.IsDefined(rounding)) throw new ArgumentOutOfRangeException(nameof(rounding));
        if (minPlainExponent > 0 || maxPlainExponent < 0) throw new ArgumentOutOfRangeException(nameof(minPlainExponent));
        SignificantDigits = significantDigits; Rounding = rounding; MinPlainExponent = minPlainExponent; MaxPlainExponent = maxPlainExponent; MaxRefinements = maxRefinements;
    }
}

/// <summary>
/// A certified decimal: both bounds of the enclosure round to these digits. Imaginary is null for an exactly real value.
/// IsApproximate marks a part shown as 0 because it was proved smaller than the display resolution, not proved zero.
/// </summary>
public sealed record NumericNumber(string Real, string? Imaginary, bool IsApproximate);

public sealed class NumericValue
{
    public bool IsMatrix { get; }
    public int Rows { get; }
    public int Columns { get; }
    /// <summary>Row-major cells; a scalar has one cell.</summary>
    public IReadOnlyList<NumericNumber> Cells { get; }
    internal NumericValue(bool matrix, int rows, int columns, NumericNumber[] cells) { IsMatrix = matrix; Rows = rows; Columns = columns; Cells = Array.AsReadOnly(cells); }
    internal Display Display => IsMatrix ? new DMatrix(Rows, Columns, Cells.Select(DisplayBuilder.Complex).ToArray()) : DisplayBuilder.Complex(Cells[0]);
    public string Text => LinearWriter.Write(Display, false);
    /// <summary>Naturplay code of the displayed decimal; continuing from it treats the digits as exact input.</summary>
    public string Code => LinearWriter.Write(Display, true);
    public string Tex => TexWriter.Write(Display);
    public override string ToString() => Text;
}

internal static class Approximator
{
    internal static NumericValue Approximate(MathValue value, NumericFormat format, ComputationSession session)
        => new(value.IsMatrix, value.Rows, value.Columns, value.Entries.Select(e => Number(e, format, session)).ToArray());
    private readonly record struct Part(string? Text, bool Approximate, Rational Next);
    internal static NumericNumber Number(Scalar value, NumericFormat format, ComputationSession session)
    {
        if (value.TryGetGaussian(out var re, out var im)) return new(Exact(re, format), im.IsZero ? null : Exact(im, format), false);
        var tolerance = new Rational(1, BigInteger.One << 64);
        for (int attempt = 0; attempt < format.MaxRefinements; attempt++)
        {
            session.Check();
            var enclosure = ScalarEvaluator.EvaluateCore(value, tolerance, Math.Min(format.MaxRefinements, 8), session);
            var real = Component(enclosure.Real, enclosure.Imaginary, format);
            var imaginary = enclosure.Imaginary is null ? new Part("0", false, tolerance) : Component(enclosure.Imaginary.Value, enclosure.Real, format);
            if (real.Text is not null && imaginary.Text is not null)
                return new(real.Text, imaginary.Text == "0" ? null : imaginary.Text, real.Approximate || imaginary.Approximate);
            tolerance = Min(real.Text is null ? real.Next : tolerance, imaginary.Text is null ? imaginary.Next : tolerance);
        }
        throw new InsufficientPrecisionException("The displayed digits could not be certified within MaxRefinements.");
    }
    private static Rational Min(Rational a, Rational b) => a < b ? a : b;
    private static Rational Power10(int exponent) => exponent >= 0 ? new Rational(BigInteger.Pow(10, exponent)) : new Rational(1, BigInteger.Pow(10, -exponent));
    private static Part Component(RealInterval x, RealInterval? other, NumericFormat format)
    {
        int n = format.SignificantDigits;
        if (x.Lower.Sign <= 0 && x.Upper.Sign >= 0)
        {
            if (x.Lower.IsZero && x.Upper.IsZero) return new("0", false, default);
            // Shown as 0 only when proved negligible beside the other part, or below an absolute resolution.
            var floor = other is { } o && (o.Lower.Sign > 0 || o.Upper.Sign < 0)
                ? Min(o.Lower.Abs(), o.Upper.Abs()) * Power10(-n - 3) : Power10(-2 * n - 20);
            var width = x.Upper - x.Lower;
            return width <= floor ? new("0", true, default) : new(null, false, Min(width, floor) / new Rational(1 << 16));
        }
        var low = Round(x.Lower, format); var high = Round(x.Upper, format);
        if (low == high) return new(Format(low.Mantissa, low.Exponent, format), false, default);
        return new(null, false, Power10(Math.Min(low.Exponent, high.Exponent) - n - 3));
    }
    private static string Exact(Rational value, NumericFormat format)
    {
        if (value.IsZero) return "0";
        var (mantissa, exponent) = Round(value, format);
        return Format(mantissa, exponent, format);
    }
    internal static int Log10Floor(Rational magnitude)
    {
        int k = (int)Math.Floor((magnitude.Numerator.GetBitLength() - magnitude.Denominator.GetBitLength()) * 0.30102999566398119521);
        while (Power10(k + 1) <= magnitude) k++;
        while (Power10(k) > magnitude) k--;
        return k;
    }
    private static (BigInteger Mantissa, int Exponent) Round(Rational value, NumericFormat format)
    {
        int n = format.SignificantDigits;
        int k = Log10Floor(value.Abs());
        int shift = n - 1 - k;
        var mantissa = shift >= 0 ? NumberFormatter.RoundToUnits(value, BigInteger.Pow(10, shift), format.Rounding)
            : NumberFormatter.RoundToUnits(value / Power10(-shift), BigInteger.One, format.Rounding);
        if (BigInteger.Abs(mantissa) == BigInteger.Pow(10, n)) { mantissa /= 10; k++; }
        return (mantissa, k);
    }
    private static string Format(BigInteger mantissa, int exponent, NumericFormat format)
    {
        // A rounded mantissa has exactly SignificantDigits digits, so trimming leaves at least one.
        var digits = BigInteger.Abs(mantissa).ToString(System.Globalization.CultureInfo.InvariantCulture).TrimEnd('0');
        string text;
        if (exponent < format.MinPlainExponent || exponent > format.MaxPlainExponent)
            text = digits[..1] + (digits.Length > 1 ? "." + digits[1..] : "") + "E" + exponent.ToString(System.Globalization.CultureInfo.InvariantCulture);
        else if (exponent < 0) text = "0." + new string('0', -exponent - 1) + digits;
        else text = digits.Length <= exponent + 1 ? digits + new string('0', exponent + 1 - digits.Length) : digits[..(exponent + 1)] + "." + digits[(exponent + 1)..];
        return mantissa.Sign < 0 ? "-" + text : text;
    }
}
