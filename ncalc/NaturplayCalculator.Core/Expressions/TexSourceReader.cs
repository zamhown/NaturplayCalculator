using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Expressions
{
    /// <summary>Reads the TeX that <see cref="ExpressionTexFormatter"/> writes for an input, and
    /// the common spellings of the same notation, back into the stored formula. It is the
    /// inverse of the formatter: a fraction comes back with the pair of its own and a delimiter
    /// around each slot, and a parenthesis only where the TeX draws one.</summary>
    public static class TexSourceReader
    {
        /// <summary>Text that can only be TeX. A plain number or sum reads the same either way.</summary>
        public static bool LooksLikeTex(string text) => text != null
            && (text.IndexOf('\\') >= 0 || text.Contains("^{") || text.Contains("_{"));

        public static bool TryRead(string tex, out string source)
        {
            source = null;
            if (tex == null || tex.Length > ExpressionLimits.MaxLength * 8) return false;
            try
            {
                var reader = new Reader(tex);
                string row = reader.Row();
                if (!reader.AtEnd) return false;
                source = row;
                return source.Length <= ExpressionLimits.MaxLength;
            }
            catch (FormatException) { return false; }
        }

        private enum Kind { Value, Operator, Prefix, Matrix }

        private sealed class Item
        {
            public Kind Kind; public string Text;
            public Item(Kind kind, string text) { Kind = kind; Text = text; }
        }

        private sealed class Reader
        {
            private static readonly HashSet<string> Named = new HashSet<string>(StringComparer.Ordinal)
                { "sin", "cos", "tan", "arcsin", "arccos", "arctan", "sinh", "cosh", "tanh", "ln", "lg", "log", "exp", "det" };
            private readonly string tex;
            private int position, depth;
            public Reader(string tex) { this.tex = tex; }
            public bool AtEnd { get { SkipSpaces(); return position >= tex.Length; } }

            private static FormatException Fail() => new FormatException();
            private void SkipSpaces() { while (position < tex.Length && char.IsWhiteSpace(tex[position])) position++; }
            private bool Next(string token) => string.CompareOrdinal(tex, position, token, 0, token.Length) == 0;
            private bool Take(string token)
            {
                SkipSpaces();
                if (!Next(token)) return false;
                position += token.Length; return true;
            }
            private void Expect(string token) { if (!Take(token)) throw Fail(); }
            private string Command()
            {
                int start = ++position;
                if (position < tex.Length && !char.IsLetter(tex[position])) return tex[position++].ToString();
                while (position < tex.Length && char.IsLetter(tex[position])) position++;
                return tex.Substring(start, position - start);
            }
            // A command name ends at the first character that is not a letter.
            private bool NextCommand(string name) => Next("\\" + name)
                && (position + name.Length + 1 >= tex.Length || !char.IsLetter(tex[position + name.Length + 1]));

            // { row }, or the single token that TeX takes as an argument.
            private string Argument()
            {
                SkipSpaces();
                if (Take("{")) { string row = Row(); Expect("}"); return row; }
                if (position >= tex.Length) throw Fail();
                if (tex[position] == '\\') { var items = new List<Item>(); Read(items); return Join(items); }
                if (!char.IsLetterOrDigit(tex[position])) throw Fail();
                return tex[position++].ToString();
            }
            private string BraceText()
            {
                Expect("{");
                int end = tex.IndexOf('}', position);
                if (end < 0) throw Fail();
                string value = tex.Substring(position, end - position);
                position = end + 1;
                return value;
            }

            public string Row()
            {
                if (++depth > ExpressionLimits.MaxDepth) throw Fail();
                var items = new List<Item>();
                while (true)
                {
                    SkipSpaces();
                    if (position >= tex.Length || tex[position] == '}' || tex[position] == ']' || tex[position] == ')' || tex[position] == '&'
                        || Next(@"\\") || NextCommand("right") || NextCommand("end")) break;
                    Read(items);
                }
                depth--;
                return Join(items);
            }

            // A function takes the parentheses written after it, so that what follows them
            // applies to the function and not to the parentheses alone.
            private static void Value(List<Item> items, string text)
            {
                if (items.Count > 0 && items[items.Count - 1].Kind == Kind.Prefix && text.StartsWith("(", StringComparison.Ordinal))
                    items[items.Count - 1] = new Item(Kind.Value, items[items.Count - 1].Text + text);
                else items.Add(new Item(Kind.Value, text));
            }
            // A postfix sign or a script belongs to the value before it; with none, it stands
            // where its operand is still to be written.
            private static void Append(List<Item> items, Func<string, string> change)
            {
                if (items.Count > 0 && (items[items.Count - 1].Kind == Kind.Value || items[items.Count - 1].Kind == Kind.Matrix))
                    items[items.Count - 1] = new Item(Kind.Value, change(items[items.Count - 1].Text));
                else Value(items, change(""));
            }

            private void Read(List<Item> items)
            {
                char c = tex[position];
                if (char.IsDigit(c) || c == '.')
                {
                    int start = position;
                    while (position < tex.Length && (char.IsDigit(tex[position]) || tex[position] == '.')) position++;
                    Value(items, tex.Substring(start, position - start));
                }
                else if (c == '\\') Command(items);
                else if (char.IsLetter(c) || c == 'π' || c == '∞') { position++; Value(items, c.ToString()); }
                else if (c == '+' || c == ',' || c == '*' || c == '÷') { position++; items.Add(new Item(Kind.Operator, c.ToString())); }
                else if (c == '-' || c == '−') { position++; items.Add(new Item(Kind.Operator, "-")); }
                else if (c == '×') { position++; items.Add(new Item(Kind.Operator, "*")); }
                else if (c == '/') { position++; items.Add(new Item(Kind.Operator, "÷")); }
                else if (c == '!') { position++; Append(items, value => value + "!"); }
                else if (c == '(')
                {
                    position++;
                    string row = Row();
                    Value(items, "(" + row + (Take(")") ? ")" : ""));
                }
                else if (c == '{')
                {
                    // Braces group without drawing anything: their content stands in the row.
                    position++;
                    while (true)
                    {
                        SkipSpaces();
                        if (position >= tex.Length) throw Fail();
                        if (tex[position] == '}') { position++; break; }
                        Read(items);
                    }
                }
                else if (c == '^')
                {
                    position++;
                    SkipSpaces();
                    if (Take(@"{\mathrm{T}}")) { Append(items, value => value + "^T"); return; }
                    string exponent = Argument();
                    Append(items, value => value + "^(" + exponent + ")");
                }
                else throw Fail();
            }

            private void Command(List<Item> items)
            {
                string name = Command();
                switch (name)
                {
                    case "left":
                    {
                        SkipSpaces();
                        if (position >= tex.Length) throw Fail();
                        char open = tex[position++];
                        string row = Row();
                        if (!NextCommand("right")) throw Fail();
                        position += 6; SkipSpaces();
                        if (position >= tex.Length) throw Fail();
                        char close = tex[position++];
                        if (open == '(' && close == ')') Value(items, "(" + row + ")");
                        else if (open == '(' && close == '.') Value(items, "(" + row);
                        else if (open == '|' && close == '|') Value(items, "Abs(" + row + ")");
                        else if (open == '.' && close == '.') Value(items, row);
                        else throw Fail();
                        return;
                    }
                    case "frac": case "dfrac": case "tfrac":
                    {
                        string numerator = Argument(), denominator = Argument();
                        Value(items, "((" + numerator + ")/(" + denominator + "))");
                        return;
                    }
                    case "sqrt":
                    {
                        string index = null;
                        if (Take("[")) { index = Row(); Expect("]"); }
                        string radicand = Argument();
                        Value(items, index == null ? "sqrt(" + radicand + ")" : "(" + radicand + ") yroot (" + index + ")");
                        return;
                    }
                    case "phantom": Argument(); Value(items, ""); return;
                    case "square": Value(items, ""); return;
                    case "pi": Value(items, "π"); return;
                    case "infty": Value(items, "∞"); return;
                    case "backslash": Value(items, "\\"); return;
                    case "times": case "cdot": items.Add(new Item(Kind.Operator, "*")); return;
                    case "div": items.Add(new Item(Kind.Operator, "÷")); return;
                    case "bmod": items.Add(new Item(Kind.Operator, " mod ")); return;
                    case "%": Append(items, value => "(" + value + "/100)"); return;
                    case "rho": items.Add(new Item(Kind.Prefix, "rho")); return;
                    case "operatorname":
                    {
                        string function = BraceText();
                        if (function == "Ans") { Value(items, "Ans"); return; }
                        if (function == "cov") function = "Cov";
                        if (!FunctionCatalog.Tokens.Contains(function, StringComparer.Ordinal)) throw Fail();
                        items.Add(new Item(Kind.Prefix, function));
                        return;
                    }
                    case "mathrm":
                    {
                        string letter = BraceText();
                        if ((letter != "C" && letter != "A") || !Take("_")) throw Fail();
                        string total = Argument();
                        Expect("^");
                        string chosen = Argument();
                        Value(items, "(" + total + ") " + (letter == "C" ? "nCr" : "nPr") + " (" + chosen + ")");
                        return;
                    }
                    case "text":
                        if (BraceText() != "^") throw Fail();
                        items.Add(new Item(Kind.Operator, "^"));
                        return;
                    case "begin":
                    {
                        string environment = BraceText();
                        if (environment != "pmatrix" && environment != "vmatrix") throw Fail();
                        var rows = new List<string>(); var cells = new List<string>(); int count = 0;
                        while (true)
                        {
                            SkipSpaces();
                            // Statistics label their rows; the labels are not cells.
                            if (Take(@"\mathrm{X:}&") || Take(@"\mathrm{Y:}&")) continue;
                            cells.Add(Row()); count++;
                            if (Take("&")) continue;
                            rows.Add(string.Join(",", cells)); cells.Clear();
                            if (Take(@"\\")) continue;
                            break;
                        }
                        Expect(@"\end"); if (BraceText() != environment) throw Fail();
                        // The trailing comma distinguishes a 1 × 1 matrix from grouping.
                        string matrix = "(" + string.Join(",,", rows) + (count == 1 ? "," : "") + ")";
                        if (environment == "vmatrix") Value(items, "Abs(" + matrix + ")");
                        // A function of a matrix is written with parentheses around the matrix.
                        else if (items.Count > 0 && items[items.Count - 1].Kind == Kind.Prefix)
                            items[items.Count - 1] = new Item(Kind.Value, items[items.Count - 1].Text + "(" + matrix + ")");
                        else items.Add(new Item(Kind.Matrix, matrix));
                        return;
                    }
                    case "{": case "}": case "_": case "#": case "&": case "$": Value(items, name); return;
                    case ",": case ";": case ":": case "!": case " ": case "quad": case "qquad": return;
                    default:
                        if (!Named.Contains(name)) throw Fail();
                        items.Add(new Item(Kind.Prefix, name));
                        return;
                }
            }

            private static string Join(List<Item> items)
            {
                var text = new StringBuilder();
                Item previous = null;
                foreach (var item in items)
                {
                    if (item.Kind != Kind.Operator && previous != null && previous.Kind != Kind.Operator)
                    {
                        // A function takes the parentheses written after it; its matrix needs them
                        // added. Any other neighbours are juxtaposed factors, kept apart by a space.
                        if (previous.Kind == Kind.Prefix && item.Kind == Kind.Matrix) { text.Append('(').Append(item.Text).Append(')'); previous = item; continue; }
                        if (previous.Kind != Kind.Prefix || item.Kind != Kind.Value || !item.Text.StartsWith("(", StringComparison.Ordinal)) text.Append(' ');
                    }
                    text.Append(item.Text);
                    previous = item;
                }
                return text.ToString();
            }
        }
    }
}
