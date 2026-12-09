using System;

namespace Naturplay.Handwriting;

/// <summary>The LaTeX a calculator can read, as a rule over the text written so far.
/// The model writes its answer one token at a time; a token is taken only if the text
/// stays the beginning of such a formula. A seven can then not be read as the letter n
/// where no such variable exists, a zero not as a degree sign, and a minus sign beside a
/// fraction bar not as an equals sign in the middle of the formula.
/// The value is immutable: appending gives the next state and leaves this one usable.</summary>
public readonly struct LatexGrammar
{
    private enum Need : byte { Nothing, Group, FirstGroup, GroupOrIndex, Opening, Closing }

    private static readonly string[] commands =
    {
        "frac", "dfrac", "tfrac", "sqrt", "left", "right", "times", "div", "cdot", "pi", "square", "Box",
        "sin", "cos", "tan", "arcsin", "arccos", "arctan", "sinh", "cosh", "tanh", "ln", "log", "lg", "exp", "quad", "qquad"
    };

    // The open groups, innermost last: p parenthesis, b braces, f the first group of a
    // fraction, k the index of a root, a an absolute value.
    private readonly string? letters, stack, command, forbidden;
    private readonly Need need;
    // opened and closed: the display brackets. written: anything but space so far.
    // value: the last thing written ends a value. ended: an equals sign closed the formula.
    private readonly bool opened, closed, written, value, ended;

    private LatexGrammar(string letters, string forbidden, string stack, string? command, Need need, bool opened, bool closed, bool written, bool value, bool ended)
    {
        this.letters = letters; this.forbidden = forbidden; this.stack = stack; this.command = command; this.need = need;
        this.opened = opened; this.closed = closed; this.written = written; this.value = value; this.ended = ended;
    }

    /// <param name="letters">The letters that are variables or constants, such as "ei".</param>
    /// <param name="forbidden">Signs that may not be written, out of / | ! . = and ÷: those for which the
    /// strokes of the pen show no evidence.</param>
    public static LatexGrammar Start(string letters, string forbidden = "") =>
        new(letters ?? throw new ArgumentNullException(nameof(letters)), forbidden ?? "", "", null, Need.Nothing, false, false, false, false, false);

    /// <summary>Whether the text written so far is a whole formula. An unfinished
    /// parenthesis is: a hand often stops before closing one.</summary>
    public bool CanEnd
    {
        get
        {
            if (need != Need.Nothing || opened && !closed) return false;
            if (command != null && (Array.IndexOf(commands, command) < 0 || After(command) != Need.Nothing)) return false;
            foreach (char open in stack ?? "") if (open != 'p') return false;
            return true;
        }
    }

    private static Need After(string name) => name switch
    {
        "frac" or "dfrac" or "tfrac" => Need.FirstGroup,
        "sqrt" => Need.GroupOrIndex,
        "left" => Need.Opening,
        "right" => Need.Closing,
        _ => Need.Nothing
    };

    private static bool Begins(string name)
    {
        foreach (string known in commands) if (known.StartsWith(name, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Writes <paramref name="text"/> after what is written. False, with
    /// <paramref name="next"/> unchanged, when the result could not begin a formula.</summary>
    public bool TryAppend(string text, out LatexGrammar next)
    {
        next = this;
        if (text == null) throw new ArgumentNullException(nameof(text));
        string letters = this.letters ?? "", stack = this.stack ?? "", forbidden = this.forbidden ?? ""; string? command = this.command;
        var need = this.need;
        bool opened = this.opened, closed = this.closed, written = this.written, value = this.value, ended = this.ended;
        foreach (char c in text)
        {
            bool space = c == ' ' || c == '\n' || c == '\t' || c == '\r';
            if (closed) { if (space) continue; return false; }
            if (command != null)
            {
                if (char.IsAsciiLetter(c))
                {
                    command += c;
                    if (ended || !Begins(command)) return false;
                    continue;
                }
                if (command.Length == 0)
                {
                    // A command of one character: the display brackets, a percent sign, a space.
                    command = null;
                    if (need != Need.Nothing) return false;
                    if (c == '[') { if (written) return false; opened = written = true; }
                    else if (c == ']')
                    {
                        if (!opened) return false;
                        foreach (char open in stack) if (open != 'p') return false;
                        closed = true;
                    }
                    else if (ended) return false;
                    else if (c == '%') { if (!value) return false; written = true; }
                    else if (c != '!' && c != ',' && c != ';' && c != ':' && c != ' ') return false;
                    continue;
                }
                if (Array.IndexOf(commands, command) < 0 || need != Need.Nothing || command == "div" && forbidden.Contains('÷')) return false;
                need = After(command); written = true;
                value = command is "pi" or "square" or "Box" || value && command is "quad" or "qquad";
                command = null;
            }
            if (space) continue;
            if (ended || forbidden.IndexOf(c) >= 0) return false;
            if (need != Need.Nothing)
            {
                // An operand is a group in braces or, as LaTeX has it, a single digit or letter.
                bool single = c is >= '0' and <= '9' || char.IsAsciiLetter(c) && letters.IndexOf(c) >= 0;
                switch (need)
                {
                    case Need.Group: if (c == '{') stack += 'b'; else if (!single) return false; break;
                    case Need.FirstGroup:
                        if (c == '{') stack += 'f';
                        else if (single) { need = Need.Group; written = true; continue; }
                        else return false;
                        break;
                    case Need.GroupOrIndex: if (c == '{') stack += 'b'; else if (c == '[') stack += 'k'; else if (!single) return false; break;
                    case Need.Opening: if (c == '(') stack += 'p'; else if (c == '|') stack += 'a'; else if (c != '.') return false; break;
                    default:
                        if (c == ')') { if (!stack.EndsWith('p')) return false; stack = stack[..^1]; }
                        else if (c == '|') { if (!stack.EndsWith('a')) return false; stack = stack[..^1]; }
                        else if (c != '.') return false;
                        break;
                }
                value = need is Need.Closing || single;
                need = Need.Nothing; written = true;
                continue;
            }
            switch (c)
            {
                case >= '0' and <= '9': value = true; break;
                case '.': break;
                case '+': case '-': case '*': case '/': case ',': value = false; break;
                case '!': if (!value) return false; break;
                // An equals sign ends the formula: it asks for the result.
                case '=':
                    if (!value) return false;
                    foreach (char open in stack) if (open != 'p') return false;
                    ended = true;
                    break;
                // A bar closes the absolute value it stands after; otherwise it opens one, which
                // it can only where a value may begin. Two ones are then not read as two bars.
                case '|':
                    if (stack.EndsWith('a')) { if (!value) return false; stack = stack[..^1]; }
                    else { if (value) return false; stack += 'a'; }
                    break;
                case '(': stack += 'p'; value = false; break;
                case ')': if (!stack.EndsWith('p')) return false; stack = stack[..^1]; value = true; break;
                case '{': stack += 'b'; value = false; break;
                case '}':
                    if (stack.EndsWith('b')) { stack = stack[..^1]; value = true; }
                    else if (stack.EndsWith('f')) { stack = stack[..^1]; need = Need.Group; value = false; }
                    else return false;
                    break;
                case ']': if (!stack.EndsWith('k')) return false; stack = stack[..^1]; need = Need.Group; value = false; break;
                case '^': need = Need.Group; value = false; break;
                case '\\': command = ""; continue;
                default: if (!char.IsAsciiLetter(c) || letters.IndexOf(c) < 0) return false; value = true; break;
            }
            written = true;
            if (stack.Length > 64) return false;
        }
        next = new LatexGrammar(letters, forbidden, stack, command, need, opened, closed, written, value, ended);
        return true;
    }
}
