using System;
using System.Collections.Generic;
using NaturplayCalculator.Expressions;

namespace NaturplayCalculator.Input
{
    /// <summary>Deletes calculator input units while retaining ordinary digit editing.</summary>
    public static class ScientificDeletion
    {
        public static InputEdit Delete(string source, int caret, int selectionLength = 0, bool backward = true)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            caret = Math.Max(0, Math.Min(source.Length, caret));
            int length = Math.Max(0, Math.Min(selectionLength, source.Length - caret));
            int target = length > 0 || !backward ? caret : caret - 1;
            if (!ExpressionPreview.IsMathCandidate(source)
                || IsCommentCharacter(source, Math.Min(source.Length - 1, target)))
                return InputEditor.Delete(source, caret, length, backward);
            if (length > 0)
            {
                int end = caret + length;
                foreach (var token in NamedTokens(source))
                    if (token.Start < end && token.End > caret)
                    { caret = Math.Min(caret, token.Start); end = Math.Max(end, token.End); }
                return Remove(source, caret, end - caret);
            }
            if (TryCollapseEmptyTemplate(source, caret, backward, out var collapsed)) return collapsed;
            if (TryRemovePercentSign(source, caret, backward, out var unsigned)) return unsigned;
            int from = -1, to = -1;
            foreach (var token in NamedTokens(source))
                if (target >= token.Start && target < token.End)
                {
                    int opening = token.End;
                    while (opening < source.Length && char.IsWhiteSpace(source[opening])) opening++;
                    if (token.Function && opening < source.Length && source[opening] == '('
                        && TryCollapseEmptyTemplate(source, opening + 1, true, out collapsed)) return collapsed;
                    from = token.Start; to = token.End;
                    break;
                }
            bool named = from >= 0;
            if (!named && target >= 0 && target < source.Length && IsOperandCharacter(source[target])) { from = target; to = target + 1; }
            if (from >= 0)
            {
                // x² is one key. The last token of an exponent written without a delimiter goes
                // with its caret, so that no caret is left waiting for an exponent.
                int before = from - 1;
                while (before >= 0 && char.IsWhiteSpace(source[before])) before--;
                bool last = to >= source.Length || !IsOperandCharacter(source[to]);
                if (before >= 0 && source[before] == '^' && last) return Remove(source, before, to - before);
                if (named) return Remove(source, from, to - from);
            }
            // Parentheses and delimiters are written in pairs and go in pairs: one that has its
            // partner is stepped over, and the pair goes when what it holds is gone.
            if (target >= 0 && target < source.Length)
            {
                if (source[target] == '(' && ClosingOf(source, target) >= 0)
                    return new InputEdit { Text = source, Caret = backward ? TemplateEntry(source, target) : target + 1 };
                if (source[target] == ')' && OpeningOf(source, target) >= 0)
                    return new InputEdit { Text = source, Caret = backward ? target : target + 1 };
            }
            return InputEditor.Delete(source, caret, 0, backward);
        }

        /// <summary>Whether Backspace or Delete at this place removes the sign of a percentage,
        /// rather than stepping into the parentheses of its value.</summary>
        public static bool RemovesPercentSign(string source, int caret, bool backward)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            caret = Math.Max(0, Math.Min(source.Length, caret));
            return ExpressionPreview.IsMathCandidate(source) && TryRemovePercentSign(source, caret, backward, out _);
        }

        private static bool IsOperandCharacter(char c) => char.IsLetterOrDigit(c) || c == '.' || c == 'π';

        // A percentage is its value with a sign after it, inside the pair every fraction
        // carries. Deleting at the sign removes the sign and that pair; the value remains.
        private static bool TryRemovePercentSign(string source, int caret, bool backward, out InputEdit edit)
        {
            edit = null;
            int open, close;
            if (backward)
            {
                close = caret - 1;
                while (close >= 0 && char.IsWhiteSpace(source[close])) close--;
                if (close < 0 || source[close] != ')') return false;
                open = OpeningOf(source, close);
            }
            else
            {
                open = caret;
                while (open < source.Length && char.IsWhiteSpace(source[open])) open++;
                if (open >= source.Length || source[open] != '(') return false;
                close = ClosingOf(source, open);
            }
            if (open < 0 || close < 0) return false;
            string inner = source.Substring(open + 1, close - open - 1);
            if (!inner.EndsWith("/100", StringComparison.Ordinal) || !OperatorEditor.IsPercentage(inner)) return false;
            string value = inner.Substring(0, inner.Length - 4);
            edit = new InputEdit { Text = source.Substring(0, open) + value + source.Substring(close + 1), Caret = backward ? open + value.Length : open };
            return true;
        }

        internal static bool TryCollapseEmptyTemplate(string source, int caret, bool backward, out InputEdit edit)
        {
            edit = null;
            if (!ExpressionPreview.IsMathCandidate(source)
                || IsCommentCharacter(source, Math.Min(source.Length - 1, backward ? caret - 1 : caret))) return false;
            int left = caret - 1, right = caret;
            while (left >= 0 && char.IsWhiteSpace(source[left])) left--;
            while (right < source.Length && char.IsWhiteSpace(source[right])) right++;
            // The complete empty template is also removable from its outside edge. The pair
            // of a fraction closes after its denominator, so more than one delimiter may end here.
            while (backward && left >= 0 && source[left] == ')')
            {
                right = left; left--;
                while (left >= 0 && char.IsWhiteSpace(source[left])) left--;
            }
            while (!backward && right < source.Length && source[right] == '(')
            {
                left = right; right++;
                while (right < source.Length && char.IsWhiteSpace(source[right])) right++;
            }
            if (left < 0 || source[left] != '(' || right < source.Length && source[right] != ')') return false;
            if (TryCollapseSlot(source, left, right, backward, out edit)) return true;
            int start = left, end = right < source.Length ? right + 1 : right;
            int preceding = left - 1;
            while (preceding >= 0 && char.IsWhiteSpace(source[preceding])) preceding--;
            foreach (var token in NamedTokens(source))
                if (token.End == preceding + 1 && token.Function)
                { start = token.Start; break; }
            if (start == left && preceding >= 0 && (source[preceding] == '√' || source[preceding] == '^' || source[preceding] == '/'))
            {
                start = preceding;
                // Both slots of a freshly inserted fraction are empty.
                if (source[preceding] == '/' && preceding >= 2 && source.Substring(preceding - 2, 2) == "()") start = preceding - 2;
            }
            else if (start == left && preceding >= 4 && source.Substring(preceding - 4, 5) == "yroot")
                start = preceding - 4;
            if (start == left)
            {
                int following = end;
                while (following < source.Length && char.IsWhiteSpace(source[following])) following++;
                // Deleting an empty numerator removes its fraction scaffold,
                // retaining a denominator that the user already entered.
                if (following < source.Length && source[following] == '/')
                {
                    end = following + 1;
                    if (end + 1 < source.Length && source[end] == '(' && source[end + 1] == ')') end += 2;
                }
            }
            edit = Remove(source, start, end - start);
            return true;
        }

        // The empty pair delimits a slot of a fraction or a root whose other slot is delimited
        // too. The structure goes, with the pair of a fraction itself; the other slot's content
        // remains, and keeps parentheses only where the surrounding expression needs them.
        private static bool TryCollapseSlot(string source, int open, int close, bool backward, out InputEdit edit)
        {
            edit = null;
            if (close >= source.Length) return false;
            int before = open - 1, after = close + 1;
            while (before >= 0 && char.IsWhiteSpace(source[before])) before--;
            while (after < source.Length && char.IsWhiteSpace(source[after])) after++;
            int start, end; string kept; bool second;
            // Each slot must be the whole operand on its side: after another operator or a
            // name, the pair belongs to that instead.
            if (EndsWithSeparator(source, before, out int separator))
            {
                // The second slot is empty: the first remains.
                int firstEnd = separator - 1;
                while (firstEnd >= 0 && char.IsWhiteSpace(source[firstEnd])) firstEnd--;
                if (firstEnd < 0 || source[firstEnd] != ')') return false;
                int firstStart = OpeningOf(source, firstEnd);
                if (firstStart < 0 || !StartsOperand(source, firstStart)) return false;
                start = firstStart; end = close + 1; second = true;
                kept = source.Substring(firstStart + 1, firstEnd - firstStart - 1);
            }
            else if (StartsOperand(source, open) && StartsWithSeparator(source, after, out int next))
            {
                // The first slot is empty: the second remains.
                while (next < source.Length && char.IsWhiteSpace(source[next])) next++;
                if (next >= source.Length || source[next] != '(') return false;
                int secondEnd = ClosingOf(source, next);
                if (secondEnd < 0) return false;
                start = open; end = secondEnd + 1; second = false;
                kept = source.Substring(next + 1, secondEnd - next - 1);
            }
            else return false;
            if (start > 0 && end < source.Length && source[start - 1] == '(' && source[end] == ')'
                && OperatorEditor.IsFractionWithOwnPair(source.Substring(start - 1, end - start + 2))) { start--; end++; }
            string head = source.Substring(0, start), tail = source.Substring(end);
            if (kept.Trim().Length > 0 && !OperatorEditor.SameDraft(head + kept + tail, head + "(" + kept + ")" + tail)) kept = "(" + kept + ")";
            edit = new InputEdit { Text = head + kept + tail, Caret = second ? start + kept.Length : start };
            return true;
        }

        private static bool StartsOperand(string source, int open)
        {
            int before = open - 1;
            while (before >= 0 && char.IsWhiteSpace(source[before])) before--;
            return before < 0 || "(+-*×÷−,".IndexOf(source[before]) >= 0;
        }
        private static bool EndsWithSeparator(string source, int last, out int start)
        {
            start = -1;
            if (last < 0) return false;
            if (source[last] == '/') { start = last; return true; }
            if (last >= 4 && source.Substring(last - 4, 5) == "yroot") { start = last - 4; return true; }
            return false;
        }
        private static bool StartsWithSeparator(string source, int first, out int end)
        {
            end = -1;
            if (first >= source.Length) return false;
            if (source[first] == '/') { end = first + 1; return true; }
            if (Matches(source, first, "yroot")) { end = first + 5; return true; }
            return false;
        }
        private static int ClosingOf(string source, int open)
        {
            int depth = 0;
            for (int i = open; i < source.Length; i++)
            {
                if (source[i] == '(') depth++;
                if (source[i] == ')' && --depth == 0) return i;
            }
            return -1;
        }
        private static int OpeningOf(string source, int close)
        {
            int depth = 0;
            for (int i = close; i >= 0; i--)
            {
                if (source[i] == ')') depth++;
                if (source[i] == '(' && --depth == 0) return i;
            }
            return -1;
        }

        internal static int TemplateEntry(string source, int outerStart)
        {
            int start = Math.Max(0, Math.Min(source.Length, outerStart));
            int preceding = start - 1;
            while (preceding >= 0 && char.IsWhiteSpace(source[preceding])) preceding--;
            foreach (var token in NamedTokens(source))
                if (token.Function && token.End == preceding + 1) return token.Start;
            if (preceding >= 0 && (source[preceding] == '√' || source[preceding] == '^' || source[preceding] == '/')) return preceding;
            return start;
        }

        private static InputEdit Remove(string source, int start, int length) =>
            new InputEdit { Text = source.Remove(start, length), Caret = start };

        private static bool IsCommentCharacter(string source, int index)
        {
            if (index < 0 || index >= source.Length) return false;
            for (int i = 0; i <= index;)
            {
                if (source[i] != '[') { i++; continue; }
                int start = i++;
                while (i < source.Length)
                {
                    char c = source[i++];
                    if (c == '\\' && i < source.Length) i++;
                    else if (c == ']') break;
                }
                if (index >= start && index < i) return true;
            }
            return false;
        }

        private static IEnumerable<(int Start, int End, bool Function)> NamedTokens(string source)
        {
            for (int i = 0; i < source.Length;)
            {
                if (source[i] == '[')
                {
                    i++;
                    while (i < source.Length)
                    {
                        char c = source[i++];
                        if (c == '\\' && i < source.Length) i++;
                        else if (c == ']') break;
                    }
                    continue;
                }
                string match = null;
                foreach (string name in FunctionCatalog.Tokens)
                    if (Matches(source, i, name)) { match = name; break; }
                bool function = match != null;
                if (match == null)
                    foreach (string name in new[] { "yroot", "nCr", "nPr", "mod", "Ans", "pi" })
                        if (Matches(source, i, name)) { match = name; break; }
                if (match == null) { i++; continue; }
                yield return (i, i + match.Length, function);
                i += match.Length;
            }
        }

        private static bool Matches(string source, int at, string name) => at + name.Length <= source.Length
            && string.Compare(source, at, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0;
    }
}
