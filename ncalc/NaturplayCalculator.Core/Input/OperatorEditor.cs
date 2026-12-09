using System;
using System.Collections.Generic;
using System.Text;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Input
{
    /// <summary>A keypad edit in the current native buffer. Offsets never refer
    /// to the outer formula; the host owns scope serialization and navigation.</summary>
    public sealed class OperatorEdit
    {
        public string Text { get; }
        public int SelectionStart { get; }
        public int SelectionLength { get; }
        public int SlotStart { get; }
        public int SlotLength { get; }
        public bool FocusSlot { get; }
        public bool CompletesOperand { get; }

        internal OperatorEdit(string text, int selectionStart, int selectionLength, int slotStart, int slotLength, bool focusSlot, bool completesOperand = false)
        {
            Text = text; SelectionStart = selectionStart; SelectionLength = selectionLength;
            SlotStart = slotStart; SlotLength = slotLength; FocusSlot = focusSlot;
            CompletesOperand = completesOperand;
        }
    }

    /// <summary>Scientific-calculator input: infix keys insert at the cursor,
    /// prefix keys open a new argument, and postfix keys bind the adjacent value.
    /// A scope limits editing; it is never an implicit operand selection.</summary>
    public static class OperatorEditor
    {
        private static readonly HashSet<string> Functions = new HashSet<string>(FunctionCatalog.Tokens, StringComparer.OrdinalIgnoreCase);

        /// <summary>Only keys requiring a left operand continue a displayed answer.
        /// Functions and grouping begin a fresh expression after a result.</summary>
        public static bool ContinuesAnswer(string operation)
        {
            string op = Normalize(operation);
            return Binary(op) != null || Postfix(op) != null || op == "power" || op == "yroot" || op == "fraction";
        }

        public static bool TryApply(string source, int selectionStart, int selectionLength, string operation,
            out OperatorEdit edit, bool followsFraction = false, int? completedOperandStart = null, int matrixRows = 2, int matrixColumns = 2)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            int start = Math.Max(0, Math.Min(source.Length, selectionStart));
            int length = Math.Max(0, Math.Min(source.Length - start, selectionLength));
            string op = Normalize(operation), binary = Binary(op), postfix = Postfix(op);
            edit = null;

            if (binary != null)
            {
                if (length > 0)
                {
                    string operand = CompleteOperand(source.Substring(start, length));
                    string body = LeftOperand(operand, binary + "1") + binary;
                    bool nested = start > 0 || start + length < source.Length;
                    string replacement = nested ? "(" + body + ")" : body;
                    int slot = start + (nested ? 1 : 0);
                    edit = new OperatorEdit(Replace(source, start, length, replacement), slot + body.Length, 0,
                        slot, body.Length, nested);
                    return true;
                }
                int pending = PendingOperatorStart(source, start);
                if (pending >= 0)
                {
                    // Minus after an operator is the sign of the operand that follows,
                    // as written on paper. The other arithmetic keys correct an unfilled
                    // binary operator.
                    if (binary == "-") return Insert(source, start, 0, binary, out edit);
                    if (binary != "+" && !TryLeftOperand(source, pending, false, false, out _, out _))
                        return NoChange(source, start, out edit);
                    return Insert(source, pending, start - pending, binary, out edit);
                }
                if (!TryLeftOperand(source, start, followsFraction, false, out _, out _)
                    && binary != "-" && binary != "+") return NoChange(source, start, out edit);
                return Insert(source, start, 0, binary, out edit);
            }

            if (op == "matrix")
            {
                if (matrixRows < 1 || matrixRows > ExpressionLimits.MaxMatrixDimension) throw new ArgumentOutOfRangeException(nameof(matrixRows));
                if (matrixColumns < 1 || matrixColumns > ExpressionLimits.MaxMatrixDimension) throw new ArgumentOutOfRangeException(nameof(matrixColumns));
                string operand = length > 0 ? CompleteOperand(source.Substring(start, length)) : "";
                string prefix = length == 0 ? ImplicitProduct(source, start, followsFraction) : "";
                var body = new StringBuilder("(");
                int localSlot = 1;
                for (int row = 0; row < matrixRows; row++)
                {
                    if (row > 0) body.Append(",,");
                    for (int column = 0; column < matrixColumns; column++)
                    {
                        if (column > 0) body.Append(',');
                        int cell = row * matrixColumns + column;
                        if (cell == 1 && operand.Length > 0) localSlot = body.Length;
                        body.Append(cell == 0 && operand.Length > 0 ? operand : "0");
                    }
                }
                // The trailing comma distinguishes a 1 × 1 matrix from grouping.
                if (matrixRows == 1 && matrixColumns == 1) body.Append(',');
                body.Append(')');
                int slot = start + prefix.Length + localSlot;
                int slotLength = matrixRows == 1 && matrixColumns == 1 && operand.Length > 0 ? operand.Length : 1;
                string tail = NeedsRightProduct(source, start + length) ? " " : "";
                edit = new OperatorEdit(Replace(source, start, length, prefix + body + tail), slot, slotLength, slot, slotLength, true);
                return true;
            }

            if (op == "group")
            {
                // Enclose the selection, or else the whole row, as one operand: the next
                // postfix, power, fraction or arithmetic key then applies to all of it.
                int from = length > 0 ? start : 0, count = length > 0 ? length : source.Length;
                string content = source.Substring(from, count);
                if (content.Trim().Length == 0)
                {
                    if (length > 0) return NoChange(source, start, out edit);
                    // Nothing to enclose yet: open an empty group to write in.
                    op = "("; length = 0;
                }
                else
                {
                    if (length == 0 && !EndsWithValue(source, source.Length)) return NoChange(source, start, out edit);
                    string operand = CompleteOperand(content);
                    string replacement = IsWrittenGroup(operand) ? operand : "(" + operand + ")";
                    edit = new OperatorEdit(Replace(source, from, count, replacement), from + replacement.Length, 0,
                        from, replacement.Length, false, true);
                    return true;
                }
            }

            string function = Prefix(op);
            if (function != null)
            {
                if (length > 0)
                {
                    string operand = CompleteOperand(source.Substring(start, length));
                    string replacement = function + operand + ")";
                    // Reuse a written argument boundary when it is exactly the
                    // selected group, but do not format or rewrite its contents.
                    if (op != "(" && IsWrittenGroup(operand))
                    {
                        string compact = function.Substring(0, function.Length - 1) + operand;
                        if (SameExpression(compact, replacement)) replacement = compact;
                    }
                    return Finish(source, start, length, replacement, true, out edit);
                }
                // The whole that the group key has just enclosed is the operand of the next
                // operator: the function takes it as its argument, and its parentheses become
                // the function's. A parenthesis closed by hand stays an ordinary factor.
                if (op != "(" && completedOperandStart is int whole && whole >= 0 && whole < start
                    && IsWrittenGroup(source.Substring(whole, start - whole)))
                {
                    string enclosed = source.Substring(whole, start - whole);
                    string taken = function.Substring(0, function.Length - 1) + enclosed, wrapped = function + enclosed + ")";
                    return Finish(source, whole, start - whole, SameExpression(taken, wrapped) ? taken : wrapped, false, out edit);
                }
                string product = ImplicitProduct(source, start, followsFraction);
                string tail = NeedsRightProduct(source, start) ? " " : "";
                // A parenthesis opened where a slot is still awaited would be read as its delimiter.
                string delimiter = op == "(" && AwaitsSlot(source, start) ? "(" : "";
                int slot = start + product.Length + delimiter.Length + function.Length;
                edit = new OperatorEdit(Replace(source, start, 0, product + delimiter + function + ")" + (delimiter.Length > 0 ? ")" : "") + tail), slot, 0, slot, 0, true);
                return true;
            }

            if (op == "power" || op == "yroot" || op == "fraction")
            {
                bool selected = length > 0;
                int end = start + length;
                if (!selected && !TryLeftOperand(source, start, followsFraction, false, out start, out end, completedOperandStart))
                {
                    start = selectionStart < 0 ? 0 : Math.Min(source.Length, selectionStart);
                    if (op == "fraction")
                    {
                        // Both slots are empty, inside the pair every fraction carries.
                        string product = EndsWithValue(source, start) ? "*" : "";
                        string factor = NeedsRightProduct(source, start) ? "*" : "";
                        // A pair written where a slot is still awaited would be read as its delimiter.
                        string slotOpen = AwaitsSlot(source, start) ? "(" : "", slotClose = slotOpen.Length > 0 ? ")" : "";
                        // Before a power or a postfix sign the page needs parentheses around a fraction.
                        string written = PrecedesPostfix(source, start) ? "(" : "";
                        int first = start + product.Length + slotOpen.Length + written.Length + 2;
                        edit = new OperatorEdit(Replace(source, start, 0, product + slotOpen + written + "(()/())" + (written.Length > 0 ? ")" : "") + slotClose + factor), first, 0, first, 0, true);
                        return true;
                    }
                    if (!StartsOperand(source, start)) return NoChange(source, start, out edit);
                    if (op == "power") return Before(source, start, "^()", out edit);
                    edit = new OperatorEdit(Replace(source, start, 0, "() yroot ()"), start + 1, 0, start + 1, 0, true);
                    return true;
                }
                length = end - start;
                string operand = CompleteOperand(source.Substring(start, length));
                string body; int slotOffset;
                if (op == "fraction")
                {
                    // A fraction carries a pair of its own and a delimiter around each slot; none
                    // of them is drawn. A parenthesis written around the operand becomes the
                    // numerator's delimiter, as when a fraction is built up by hand.
                    body = "(" + (IsWrittenGroup(operand) ? operand : "(" + WithOwnPair(operand) + ")") + "/())";
                    slotOffset = body.Length - 2;
                    // Its pair is never drawn: before a power or a postfix sign the fraction
                    // takes a written pair, because the page needs parentheses there.
                    if (PrecedesPostfix(source, end)) { body = "(" + body + ")"; slotOffset++; }
                }
                else
                {
                    string token = op == "power" ? "^" : " yroot ";
                    body = Base(operand, token + "1") + token + "()";
                    slotOffset = body.Length - 1;
                    if (NeedsProtection(source, start, length, body.Replace("()", "(1)"))) { body = "(" + body + ")"; slotOffset++; }
                }
                string after = end < source.Length && NeedsRightProduct(source, end) ? "*" : "";
                int slotIndex = start + slotOffset;
                edit = new OperatorEdit(Replace(source, start, length, body + after), slotIndex, 0, slotIndex, 0, true);
                return true;
            }

            if (postfix != null)
            {
                bool selected = length > 0;
                int end = start + length;
                if (!selected && !TryLeftOperand(source, start, followsFraction, false, out start, out end, completedOperandStart))
                {
                    start = Math.Max(0, Math.Min(source.Length, selectionStart));
                    // A percentage is a fraction and needs its value first. Any other postfix
                    // key is written where its operand will be typed, without a parenthesis.
                    if (op == "percent" || !StartsOperand(source, start)) return NoChange(source, start, out edit);
                    return Before(source, start, postfix, out edit);
                }
                length = end - start;
                string operand = CompleteOperand(source.Substring(start, length));
                string replacement = Base(operand, postfix) + postfix;
                // A percentage is a fraction, and like every fraction carries a pair of its own.
                // The pair of a fraction is never drawn: before a power or a postfix sign the
                // percentage takes a written pair as well.
                if (op == "percent") replacement = PrecedesPostfix(source, end) ? "((" + replacement + "))" : "(" + replacement + ")";
                return Finish(source, start, length, replacement, selected, out edit);
            }
            return false;
        }

        /// <summary>A postfix or power key pressed inside an empty written parenthesis applies to the
        /// parenthesis: there is no other operand for it. The cursor stays inside, where the
        /// content is still to be written. Positions refer to the whole source.</summary>
        public static bool TryApplyToEmptyGroup(string source, int caret, string operation, out OperatorEdit edit)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            edit = null;
            string op = Normalize(operation), sign = op == "power" ? "^()" : op == "percent" ? null : Postfix(op);
            if (sign == null) return false;
            caret = Math.Max(0, Math.Min(source.Length, caret));
            int open = caret - 1, close = caret;
            while (open >= 0 && char.IsWhiteSpace(source[open])) open--;
            while (close < source.Length && char.IsWhiteSpace(source[close])) close++;
            if (open < 0 || close >= source.Length || source[open] != '(' || source[close] != ')' || !IsWrittenPairAt(source, open, close)) return false;
            string head = source.Substring(0, open), group = source.Substring(open, close - open + 1), tail = source.Substring(close + 1);
            // What already stands after the parenthesis keeps applying to the result: squaring
            // (▮)² again gives ((▮)²)², not (▮) to the power 2².
            bool enclose = !SameDraft(head + group + sign + tail, head + "(" + group + sign + ")" + tail);
            int inside = caret + (enclose ? 1 : 0);
            edit = new OperatorEdit(head + (enclose ? "(" : "") + group + sign + (enclose ? ")" : "") + tail, inside, 0, inside, 0, true);
            return true;
        }

        // A pair the user wrote, as opposed to the parentheses of a function or the delimiter
        // of a slot: decided by what stands beside it, as on the page.
        private static bool IsWrittenPairAt(string source, int open, int close)
        {
            if (AwaitsSlot(source, open)) return false;
            string left = MaskComments(source.Substring(0, open)).TrimEnd(), right = MaskComments(source.Substring(close + 1)).TrimStart();
            foreach (string name in new[] { "nCr", "nPr", "√" })
                if (left.EndsWith(name, StringComparison.Ordinal)) return false;
            foreach (string name in FunctionCatalog.Tokens)
                if (left.EndsWith(name, StringComparison.OrdinalIgnoreCase)
                    && (left.Length == name.Length || !char.IsLetter(left[left.Length - name.Length - 1]))) return false;
            foreach (string name in new[] { "/", "yroot", "nCr", "nPr" })
                if (right.StartsWith(name, StringComparison.Ordinal)) return false;
            return true;
        }

        private static string Normalize(string operation)
        {
            if (operation == null) throw new ArgumentNullException(nameof(operation));
            string op = operation.Trim();
            switch (op)
            {
                case "−": return "-";
                case "×": return "*";
                case "/": case "÷": return "÷";
                case "xʸ": case "^": return "power";
                case "x²": case "^2": return "square";
                case "1/x": case "^(-1)": return "reciprocal";
                case "n!": case "!": return "factorial";
                case "n!!": case "!!": return "double-factorial";
                case "%": case "/100": return "percent";
                case "^T": case "transpose": return "transpose";
                case "eˣ": case "e^(": return "exp";
                case "10ˣ": case "10^(": return "exp10";
                case "√": return "sqrt";
                case "2x2": case "矩阵": return "matrix";
                case "a/b": return "fraction";
            }
            if (op.Length > 1 && op.EndsWith("(", StringComparison.Ordinal)) op = op.Substring(0, op.Length - 1);
            if (op == "log") return "lg";
            if (op == "E") return "Ex";
            if (op == "D") return "Dx";
            return op;
        }

        private static string Binary(string op)
        {
            switch (op)
            {
                case "+": case "-": case "*": case "÷": return op;
                case "nCr": case "nPr": case "mod": return " " + op + " ";
                default: return null;
            }
        }
        private static string Postfix(string op)
        {
            switch (op)
            {
                case "square": return "^2";
                case "reciprocal": return "^(-1)";
                case "factorial": return "!";
                case "double-factorial": return "!!";
                case "percent": return "/100";
                case "transpose": return "^T";
                default: return null;
            }
        }
        private static string Prefix(string op)
        {
            if (op == "(") return "(";
            if (op == "exp") return "e^(";
            if (op == "exp10") return "10^(";
            if (Functions.Contains(op)) return FunctionCatalog.Canonical(op) + "(";
            return null;
        }

        private static bool Insert(string source, int start, int length, string value, out OperatorEdit edit)
        {
            edit = new OperatorEdit(Replace(source, start, length, value), start + value.Length, 0, start, value.Length, false);
            return true;
        }
        private static bool Before(string source, int start, string value, out OperatorEdit edit)
        {
            edit = new OperatorEdit(Replace(source, start, 0, value), start, 0, start, 0, false);
            return true;
        }
        private static bool NoChange(string source, int caret, out OperatorEdit edit)
        {
            edit = new OperatorEdit(source, caret, 0, caret, 0, false); return true;
        }
        private static bool Finish(string source, int start, int length, string replacement, bool selected, out OperatorEdit edit)
        {
            if (NeedsProtection(source, start, length, replacement)) replacement = "(" + replacement + ")";
            string tail = !selected && NeedsRightProduct(source, start + length) ? "*" : "";
            edit = new OperatorEdit(Replace(source, start, length, replacement + tail),
                selected ? start : start + replacement.Length, selected ? replacement.Length : 0, start, replacement.Length, false, true);
            return true;
        }
        private static string Replace(string source, int start, int length, string inserted) => source.Remove(start, length).Insert(start, inserted);

        private static string ImplicitProduct(string source, int caret, bool followsFraction)
        {
            if (!EndsWithValue(source, caret)) return "";
            // Exiting a visual fraction establishes a completed operand. A
            // factor outside it must not re-enter its linear denominator.
            return followsFraction ? "*" : " ";
        }

        private static bool NeedsProtection(string source, int start, int length, string replacement)
        {
            if (start == 0 && length == source.Length) return false;
            string plain = Replace(source, start, length, replacement);
            string grouped = Replace(source, start, length, "(" + replacement + ")");
            return !SameExpression(CompleteOperand(plain), CompleteOperand(grouped));
        }
        private static string LeftOperand(string operand, string following)
        {
            string grouped = "(" + operand + ")";
            return SameExpression(operand + following, grouped + following) ? operand : grouped;
        }
        // The operand of a postfix operator or a power. The pair of a fraction is never
        // drawn, so a fraction takes a written pair here: the page needs parentheses.
        private static string Base(string operand, string following)
        {
            string value = LeftOperand(operand, following);
            return IsFractionWithOwnPair(value) ? "(" + value + ")" : value;
        }
        // A pair around one whole fraction and nothing else: the fraction's own pair.
        internal static bool IsFractionWithOwnPair(string value)
        {
            if (!IsWholeGroup(value)) return false;
            string inner = value.Substring(1, value.Length - 2);
            if (IsWholeGroup(inner)) return false;
            try
            {
                var root = new ExpressionParser().ParsePreview(inner).Root;
                return root.Kind == ExpressionKind.Binary && root.Text == "/" && root.SourceIndex >= 0
                    && root.SourceIndex < inner.Length && inner[root.SourceIndex] == '/';
            }
            catch (MathException) { return false; }
        }
        // value/100 as the percent key writes it: the whole text is one fraction over a bare 100.
        internal static bool IsPercentage(string inner)
        {
            if (IsWholeGroup(inner)) return false;
            try
            {
                var root = new ExpressionParser().ParsePreview(inner).Root;
                return root.Kind == ExpressionKind.Binary && root.Text == "/" && root.SourceIndex == inner.Length - 4
                    && inner[root.SourceIndex] == '/' && root.Children[1].Kind == ExpressionKind.Number && root.Children[1].Text == "100";
            }
            catch (MathException) { return false; }
        }
        // The pair written directly after ^, / or the operator of a root delimits that slot.
        private static bool AwaitsSlot(string source, int caret)
        {
            string left = MaskComments(source.Substring(0, caret)).TrimEnd();
            return left.EndsWith("^", StringComparison.Ordinal) || left.EndsWith("/", StringComparison.Ordinal)
                || left.EndsWith("yroot", StringComparison.Ordinal);
        }
        private static bool PrecedesPostfix(string source, int at)
        {
            string rest = MaskComments(source.Substring(at)).TrimStart();
            return rest.Length > 0 && (rest[0] == '^' || rest[0] == '!');
        }
        // A fraction written without the pair of its own, as in an older or pasted source.
        private static string WithOwnPair(string value)
        {
            if (IsWholeGroup(value) || !IsFractionWithOwnPair("(" + value + ")")) return value;
            return "(" + value + ")";
        }
        // A parenthesis the user wrote around a whole value.
        private static bool IsWrittenGroup(string value) => IsWholeGroup(value) && !IsFractionWithOwnPair(value);
        internal static bool SameExpression(string left, string right)
        {
            try { return SameTree(new ExpressionParser().Parse(left).Root, new ExpressionParser().Parse(right).Root); }
            catch (MathException) { return false; }
        }
        // The same structure, for sources that may still be incomplete.
        internal static bool SameDraft(string left, string right)
        {
            try { return SameTree(new ExpressionParser().ParsePreview(left).Root, new ExpressionParser().ParsePreview(right).Root); }
            catch (MathException) { return false; }
        }
        private static bool SameTree(ExpressionNode left, ExpressionNode right)
        {
            if (left.Kind != right.Kind || left.Text != right.Text || left.Rows != right.Rows
                || left.Columns != right.Columns || left.Children.Count != right.Children.Count) return false;
            for (int i = 0; i < left.Children.Count; i++) if (!SameTree(left.Children[i], right.Children[i])) return false;
            return true;
        }

        private static bool TryLeftOperand(string source, int caret, bool followsFraction, bool includeSign, out int start, out int end,
            int? completedOperandStart = null)
        {
            start = end = caret;
            // The host knows whether the cursor just completed a template or
            // postfix value. Retain that exact value across chained postfix
            // keys instead of inferring it from the linear spelling again.
            if (completedOperandStart.HasValue && completedOperandStart.Value >= 0 && completedOperandStart.Value < caret)
            { start = completedOperandStart.Value; return true; }
            int rowStart = CurrentRowStart(source, caret);
            string row = source.Substring(rowStart, caret - rowStart).TrimEnd();
            if (row.Length == 0) return false;
            try
            {
                var node = new ExpressionParser().ParsePreview(row).Root;
                while (true)
                {
                    if (node.Kind == ExpressionKind.Placeholder || node.Kind == ExpressionKind.DraftLiteral || node.Kind == ExpressionKind.DraftRow) return false;
                    string written = row.Substring(node.SourceStart, node.SourceLength);
                    if (IsWholeGroup(written)) break;
                    if (node.Kind == ExpressionKind.Unary && !includeSign) { node = node.Children[0]; continue; }
                    // A visual fraction can be the rhs of an ordinary ÷. Only
                    // its written '/' is a completed fraction boundary; the
                    // outer ÷ must still descend to the adjacent right value.
                    bool completedFraction = followsFraction && node.Text == "/"
                        && node.SourceIndex >= 0 && node.SourceIndex < row.Length && row[node.SourceIndex] == '/';
                    if (node.Kind == ExpressionKind.Binary && node.Text != "^" && node.Text != "yroot" && !completedFraction)
                    { node = node.Children[1]; continue; }
                    break;
                }
                if (ContainsMissing(node)) return false;
                start = rowStart + node.SourceStart;
                end = rowStart + node.SourceStart + node.SourceLength;
                return end == rowStart + row.Length && end > start;
            }
            catch (MathException) { return false; }
        }
        private static bool ContainsMissing(ExpressionNode node)
        {
            if (node.Kind == ExpressionKind.Placeholder || node.Kind == ExpressionKind.DraftLiteral) return true;
            foreach (var child in node.Children) if (ContainsMissing(child)) return true;
            return false;
        }

        // Ignore operators and brackets inside the calculator's written comments.
        private static string MaskComments(string text)
        {
            char[] chars = text.ToCharArray(); bool comment = false, escaped = false;
            for (int i = 0; i < chars.Length; i++)
            {
                char c = chars[i];
                if (!comment && c == '[') { comment = true; escaped = false; chars[i] = ' '; continue; }
                if (!comment) continue;
                chars[i] = ' ';
                if (c == ']' && !escaped) comment = false;
                escaped = c == '\\' && !escaped;
            }
            return new string(chars);
        }
        private static int CurrentRowStart(string source, int caret)
        {
            string clean = MaskComments(source.Substring(0, caret));
            var levels = new Stack<int>(); levels.Push(0);
            for (int i = 0; i < clean.Length; i++)
            {
                if (clean[i] == '(') levels.Push(i + 1);
                else if (clean[i] == ')' && levels.Count > 1) levels.Pop();
                else if (clean[i] == ',') { levels.Pop(); levels.Push(i + 1); }
            }
            return levels.Peek();
        }
        private static bool EndsWithValue(string source, int caret) => TryLeftOperand(source, caret, false, false, out _, out _);
        // Where a new operand may begin: at the start of a row or after an operator.
        private static bool StartsOperand(string source, int caret)
        {
            int row = CurrentRowStart(source, caret);
            return MaskComments(source.Substring(row, caret - row)).Trim().Length == 0 || PendingOperatorStart(source, caret) >= 0;
        }
        private static bool NeedsRightProduct(string source, int at)
        {
            string rest = MaskComments(source.Substring(at)).TrimStart();
            return rest.Length > 0 && (char.IsLetterOrDigit(rest[0]) || rest[0] == '.' || rest[0] == '(' || rest[0] == 'π' || rest[0] == '√');
        }
        private static int PendingOperatorStart(string source, int caret)
        {
            int row = CurrentRowStart(source, caret);
            string left = MaskComments(source.Substring(row, caret - row)).TrimEnd();
            int signs = left.Length;
            while (signs > 0 && (left[signs - 1] == '-' || left[signs - 1] == '+')) signs--;
            string before = left.Substring(0, signs).TrimEnd();
            foreach (string token in new[] { "nCr", "nPr", "mod", "*", "/", "×", "÷" })
                if (before.EndsWith(token, StringComparison.Ordinal)) return row + before.Length - token.Length;
            return signs < left.Length ? row + signs : -1;
        }
        internal static bool IsWholeGroup(string value)
        {
            if (value.Length < 2 || value[0] != '(' || value[value.Length - 1] != ')') return false;
            string clean = MaskComments(value); int depth = 0;
            for (int i = 0; i < clean.Length; i++)
            {
                if (clean[i] == '(') depth++;
                if (clean[i] == ')' && --depth == 0) return i == clean.Length - 1;
            }
            return false;
        }
        private static string CompleteOperand(string text)
        {
            int depth = 0; bool comment = false, escaped = false;
            foreach (char c in text)
            {
                if (comment) { if (c == ']' && !escaped) comment = false; escaped = c == '\\' && !escaped; continue; }
                if (c == '[') { comment = true; escaped = false; continue; }
                if (c == '(') depth++;
                if (c == ')' && depth > 0) depth--;
            }
            return text + (comment ? (escaped ? "\\]" : "]") : "") + new string(')', depth);
        }
    }
}
