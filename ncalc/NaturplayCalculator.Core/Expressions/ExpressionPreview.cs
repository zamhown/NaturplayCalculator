using System;
using System.Collections.Generic;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Expressions
{
    /// <summary>A display-only recovery result. It never substitutes for the actual
    /// input passed to CalculationEngine, Ans or persistent history.</summary>
    public sealed class ExpressionPreview
    {
        public ExpressionNode Root { get; private set; }
        public TexExpression Formula { get; private set; }
        public IReadOnlyList<string> Comments { get; private set; }
        public bool IsLimited { get; private set; }

        public static bool IsMathCandidate(string input)
        {
            string text = (input ?? "").TrimStart();
            if (text.Length == 0) return true;
            if (text[0] == '{' || text[0] == '"' || text[0] == '\'') return false;
            if (text[0] == '<' && text.Length > 1 && (char.IsLetter(text[1]) || text[1] == '?' || text[1] == '!')) return false;
            if (text[0] == '[')
            {
                string content = text.Substring(1).TrimStart();
                if (content.Length > 0 && (char.IsDigit(content[0]) || "\"{}[]-".IndexOf(content[0]) >= 0
                    || content.StartsWith("true", StringComparison.Ordinal) || content.StartsWith("false", StringComparison.Ordinal) || content.StartsWith("null", StringComparison.Ordinal))) return false;
            }
            return true;
        }

        /// <summary>The formula as standard TeX for the clipboard: what the page shows, without
        /// the markers the editor keeps for itself. The operand still awaited at either end is
        /// not part of the text. Null for text that is not a formula.</summary>
        public static string ToTex(string input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            if (input.Trim().Length == 0 || input.Length > ExpressionLimits.MaxLength || !IsMathCandidate(input)) return null;
            try
            {
                var root = new ExpressionParser().ParsePreview(input).Root;
                string tex = new ExpressionTexFormatter().Format(root, true, false, input, true).Latex;
                const string box = @"\square ";
                while (tex.StartsWith(box, StringComparison.Ordinal)) tex = tex.Substring(box.Length);
                while (tex.EndsWith(box, StringComparison.Ordinal)) tex = tex.Substring(0, tex.Length - box.Length);
                return tex;
            }
            catch (MathException) { return null; }
        }

        public static ExpressionPreview Create(string input, bool implicitProducts = false, bool foldNumbers = false)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            int length = Math.Min(input.Length, ExpressionLimits.MaxLength);
            while (true)
            {
                try
                {
                    var parsed = new ExpressionParser().ParsePreview(input.Substring(0, length));
                    bool limited = length < input.Length;
                    var root = limited ? ExpressionNode.DraftRow(new[] { parsed.Root, ExpressionNode.DraftLiteral("…", -1) }) : parsed.Root;
                    return new ExpressionPreview { Root = root, Formula = new ExpressionTexFormatter().Format(root, implicitProducts, foldNumbers, input.Substring(0, length)),
                        Comments = parsed.Comments, IsLimited = limited };
                }
                catch (MathException)
                {
                    // Resource limits stay bounded. Show a structured prefix and an
                    // explicit ellipsis/limit notice instead of raw-text fallback.
                    if (length == 0) throw;
                    length /= 2;
                }
            }
        }
    }
}
