using System;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Expressions
{
    /// <summary>Gives every fraction in a source from outside the keypad the pair of its own
    /// that the keypad always writes. That pair is never drawn; with it in place, any other
    /// pair around the fraction is a parenthesis the user wrote, and is always drawn.</summary>
    public static class SourceCanonicalizer
    {
        public static string Normalize(string source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.IndexOf('/') < 0 || !ExpressionPreview.IsMathCandidate(source)) return source;
            // Each pass adds one pair; a pass can only reduce the number still missing.
            for (int pass = 0; pass < 256; pass++)
            {
                ExpressionPreview preview;
                try { preview = ExpressionPreview.Create(source, true); }
                catch (MathException) { return source; }
                if (preview.IsLimited) return source;
                SourceSpan span;
                if (preview.Formula.BareFractions.Count > 0) span = preview.Formula.BareFractions[0];
                // The parentheses an older version drew under a power or a postfix sign without storing them.
                else if (preview.Formula.UnfencedFractions.Count > 0) span = preview.Formula.UnfencedFractions[0];
                else return source;
                if (span.Start < 0 || span.End > source.Length || span.End <= span.Start) return source;
                source = source.Insert(span.End, ")").Insert(span.Start, "(");
            }
            return source;
        }
    }
}
