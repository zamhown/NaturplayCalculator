namespace NaturplayMath.Text;

/// <summary>
/// The mathematical subset of LaTeX, including every form the calculator writes: \frac, \sqrt[n], ^{…}, \left…\right,
/// |…|, \lfloor, \lceil, pmatrix/bmatrix/vmatrix, \binom, C_{n}^{k}, \bmod, \times, \cdot, \div and named functions.
/// Juxtaposition follows the Naturplay precedence; an unparenthesized function argument extends over the
/// following implicit product (\sin 2x is sin(2x)) and stops at the next function.
/// </summary>
internal sealed class TexParser
{
    private enum K { End, Number, Letter, Command, Open, Close, Caret, Underscore, Ampersand, RowBreak, Operator }
    private readonly record struct Token(K Kind, string Text, int Index, int End);
    private static readonly Dictionary<string, string> Greek = new(StringComparer.Ordinal)
    {
        ["pi"] = "π", ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ", ["epsilon"] = "ε", ["varepsilon"] = "ε", ["zeta"] = "ζ",
        ["eta"] = "η", ["theta"] = "θ", ["vartheta"] = "θ", ["iota"] = "ι", ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ", ["nu"] = "ν",
        ["xi"] = "ξ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ", ["phi"] = "φ", ["varphi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
        ["Gamma"] = "Γ", ["Delta"] = "Δ", ["Theta"] = "Θ", ["Lambda"] = "Λ", ["Xi"] = "Ξ", ["Sigma"] = "Σ", ["Phi"] = "Φ", ["Psi"] = "Ψ", ["Omega"] = "Ω"
    };
    private static readonly Dictionary<string, string> Functions = new(StringComparer.Ordinal)
    {
        ["sin"] = "sin", ["cos"] = "cos", ["tan"] = "tan", ["arcsin"] = "arcsin", ["arccos"] = "arccos", ["arctan"] = "arctan",
        ["sinh"] = "sinh", ["cosh"] = "cosh", ["tanh"] = "tanh", ["ln"] = "ln", ["lg"] = "lg", ["log"] = "log", ["exp"] = "exp",
        ["det"] = "det", ["arg"] = "arg", ["Re"] = "re", ["Im"] = "im", ["rho"] = "rho"
    };
    private static readonly Dictionary<string, string> Inverse = new(StringComparer.Ordinal)
    { ["sin"] = "arcsin", ["cos"] = "arccos", ["tan"] = "arctan", ["sinh"] = "arsh", ["cosh"] = "arch", ["tanh"] = "arth" };
    private static readonly HashSet<string> Ignored = new(StringComparer.Ordinal)
    { ",", ":", ";", "!", " ", "quad", "qquad", "displaystyle", "textstyle", "scriptstyle", "big", "Big", "bigg", "Bigg", "bigl", "bigr", "Bigl", "Bigr", "biggl", "biggr", "Biggl", "Biggr", "limits", "nolimits" };
    private static readonly HashSet<string> Closers = new(StringComparer.Ordinal) { "right", "rvert", "rfloor", "rceil", "end" };
    private readonly List<Token> tokens = [];
    private readonly List<string> comments = [];
    private readonly ParseLimits limits;
    private readonly ComputationSession session;
    private readonly string source;
    private int position, depth, bars;
    private Token Current => tokens[position];
    private int ConsumedEnd => tokens[position - 1].End;
    private TexParser(string source, ParseLimits limits, ComputationSession session) { this.source = source; this.limits = limits; this.session = session; }

    internal static MathDocument Parse(string input, ParseLimits limits, ComputationSession session)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Length > limits.MaxLength * 4) throw new CalculationBudgetExceededException();
        var parser = new TexParser(input, limits, session);
        parser.Tokenize();
        var root = parser.Expression(0);
        if (parser.Current.Kind != K.End) throw parser.Fail();
        return new(input, InputSyntax.Tex, root, parser.comments.AsReadOnly());
    }
    private MathException Fail() => SyntaxNode.Invalid(Current.Index, Current.End - Current.Index);
    private MathException Unsupported(Token token) => new MathException(MathErrorCode.UnsupportedNotation, "Unsupported TeX notation \\" + token.Text + ".").AtSource(token.Index, token.End - token.Index);
    private bool Is(K kind, string? text = null) => Current.Kind == kind && (text is null || Current.Text == text);
    private bool IsCommand(params string[] names) => Current.Kind == K.Command && names.Contains(Current.Text);
    private Token Take() => tokens[position++];
    private Token At(int offset) => tokens[Math.Min(position + offset, tokens.Count - 1)];
    private static bool IsTransposeMark(Token token) => token.Kind == K.Letter ? token.Text == "T" : token.Kind == K.Command && (token.Text == "top" || token.Text == "intercal");
    private static bool IsMinusOne(SyntaxNode? node) => node is { Kind: SyntaxKind.Unary } && node.Children[0].Kind == SyntaxKind.Number && node.Children[0].Text == "1";
    private void Expect(K kind, string? text = null) { if (!Is(kind, text)) throw Fail(); position++; }

    private SyntaxNode Expression(int minimum, bool argument = false)
    {
        session.Check();
        if (++depth > 4 * limits.MaxDepth + 64) throw new CalculationBudgetExceededException();
        try
        {
            int start = Current.Index;
            SyntaxNode left;
            if (Is(K.Operator, "-")) { var minus = Take(); left = SyntaxNode.Unary(Expression(25, argument), minus.Index); }
            else if (Is(K.Operator, "+")) { Take(); left = Expression(25, argument); }
            else left = Primary();
            left = left.WithSpan(start, ConsumedEnd);
            while (true)
            {
                session.Check();
                if (Is(K.Operator, "!") || Is(K.Operator, "!!"))
                {
                    if (40 < minimum) break;
                    left = SyntaxNode.Call(Take().Text == "!" ? "fact" : "dfact", left, start).WithSpan(start, ConsumedEnd);
                    continue;
                }
                if (Is(K.Caret))
                {
                    if (30 < minimum) break;
                    Take();
                    left = Superscript(left).WithSpan(start, ConsumedEnd);
                    continue;
                }
                string? op = Is(K.Operator, "+") || Is(K.Operator, "-") ? Current.Text
                    : Is(K.Operator, "*") || IsCommand("times", "cdot", "ast") ? "*"
                    : Is(K.Operator, "/") || IsCommand("div") ? "/"
                    : IsCommand("bmod", "mod") ? "mod" : null;
                bool implicitProduct = op is null && StartsPrimary() && !(argument && StartsFunction());
                if (op is null && !implicitProduct) break;
                int precedence = implicitProduct ? 25 : op is "+" or "-" ? 10 : 20;
                if (precedence < minimum) break;
                if (!implicitProduct) Take();
                var right = Expression(precedence + 1, argument);
                left = SyntaxNode.Binary(op ?? "*", left, right, implicitProduct).WithSpan(start, ConsumedEnd);
            }
            return left;
        }
        finally { depth--; }
    }
    private bool StartsPrimary() => Current.Kind switch
    {
        K.Number or K.Letter or K.Open => true,
        K.Operator => Current.Text == "(" || Current.Text == "[" || Current.Text == "|" && bars == 0,
        // Operator commands were consumed before this test; only closing structure ends a product.
        K.Command => !Closers.Contains(Current.Text),
        _ => false
    };
    private bool StartsFunction() => Current.Kind == K.Command && (Functions.ContainsKey(Current.Text) || Current.Text == "operatorname");
    /// <summary>A braced group or a single token, as TeX reads a macro argument.</summary>
    private SyntaxNode Argument()
    {
        if (Is(K.Open)) { int start = Take().Index; var body = Expression(0); Expect(K.Close); return body.WithSpan(start, ConsumedEnd); }
        if (Is(K.Number) || Is(K.Letter)) return Atom(Take());
        if (Is(K.Command)) return Primary();
        throw Fail();
    }
    private SyntaxNode Superscript(SyntaxNode basis)
    {
        if (IsCommand("top", "intercal") || Is(K.Letter, "T")) { var t = Take(); return SyntaxNode.Call("transpose", basis, t.Index); }
        if (Is(K.Open) && At(2).Kind == K.Close && IsTransposeMark(At(1)))
        {
            int at = Take().Index; Take(); Take();
            return SyntaxNode.Call("transpose", basis, at);
        }
        if (Is(K.Open) && At(1).Kind == K.Command && At(1).Text == "mathrm" && At(2).Kind == K.Open && At(3).Text == "T" && At(4).Kind == K.Close && At(5).Kind == K.Close)
        {
            int at = Take().Index; position += 5;
            return SyntaxNode.Call("transpose", basis, at);
        }
        return SyntaxNode.Binary("^", basis, Argument());
    }
    private SyntaxNode Atom(Token token) => token.Kind == K.Number
        ? SyntaxNode.Number(token.Text, token.Index, token.End - token.Index)
        : SyntaxNode.Symbol(token.Text, token.Index, token.End - token.Index);
    private SyntaxNode Group(string close)
    {
        int start = ConsumedEnd - 1;
        var body = Expression(0);
        Expect(K.Operator, close);
        return body.WithSpan(start, ConsumedEnd);
    }
    private SyntaxNode Primary()
    {
        var token = Current;
        switch (token.Kind)
        {
            case K.Number: Take(); return Atom(token);
            case K.Letter:
                Take();
                if (token.Text is "C" or "A" or "P" && Is(K.Underscore)) return Combination(token);
                return Atom(token);
            case K.Open:
                Take();
                var body = Expression(0); Expect(K.Close);
                return body.WithSpan(token.Index, ConsumedEnd);
            case K.Operator when token.Text == "(": Take(); return Group(")");
            case K.Operator when token.Text == "[": Take(); return Group("]");
            case K.Operator when token.Text == "|":
                Take(); bars++;
                var inside = Expression(0); bars--;
                Expect(K.Operator, "|");
                return SyntaxNode.Call("Abs", inside, token.Index).WithSpan(token.Index, ConsumedEnd);
            case K.Command: return Command(Take());
            default: throw Fail();
        }
    }
    private SyntaxNode Combination(Token letter)
    {
        Take();
        var n = Argument();
        Expect(K.Caret);
        var k = Argument();
        return SyntaxNode.Binary(letter.Text == "C" ? "nCr" : "nPr", n, k).WithSpan(letter.Index, ConsumedEnd);
    }
    private string Word()
    {
        Expect(K.Open);
        var text = new System.Text.StringBuilder();
        while (!Is(K.Close)) { if (Is(K.End)) throw Fail(); text.Append(Take().Text); }
        Take();
        return text.ToString();
    }
    private SyntaxNode Command(Token token)
    {
        string name = token.Text;
        if (Greek.TryGetValue(name, out var letter)) return SyntaxNode.Symbol(letter, token.Index, token.End - token.Index);
        if (Functions.TryGetValue(name, out var function)) return Apply(function, token);
        switch (name)
        {
            case "frac" or "dfrac" or "tfrac" or "cfrac":
                var numerator = Argument(); var denominator = Argument();
                return SyntaxNode.Binary("/", numerator, denominator).WithSpan(token.Index, ConsumedEnd);
            case "binom" or "dbinom" or "tbinom":
                var n = Argument(); var k = Argument();
                return SyntaxNode.Binary("nCr", n, k).WithSpan(token.Index, ConsumedEnd);
            case "sqrt":
                SyntaxNode? degree = null;
                if (Is(K.Operator, "[")) { Take(); degree = Expression(0); Expect(K.Operator, "]"); }
                var radicand = Argument();
                return (degree is null ? SyntaxNode.Call("sqrt", radicand, token.Index) : SyntaxNode.Binary("yroot", radicand, degree)).WithSpan(token.Index, ConsumedEnd);
            case "left": return Fenced(token);
            case "lvert": case "lfloor": case "lceil":
                var inner = Expression(0);
                Expect(K.Command, name == "lvert" ? "rvert" : name == "lfloor" ? "rfloor" : "rceil");
                return SyntaxNode.Call(name == "lvert" ? "Abs" : name == "lfloor" ? "floor" : "ceil", inner, token.Index).WithSpan(token.Index, ConsumedEnd);
            case "overline" or "bar":
                var conjugated = Argument();
                return SyntaxNode.Call("conj", conjugated, token.Index).WithSpan(token.Index, ConsumedEnd);
            case "mathit" or "mathbf" or "mathnormal" or "boldsymbol":
                return Argument();
            case "operatorname" or "mathrm":
                int wordStart = Current.Index;
                var word = Word();
                if (word is "e" or "i" or "Ans" or "T") return SyntaxNode.Symbol(word, wordStart + 1, word.Length);
                if (name == "mathrm" && word.Length == 1)
                    return word is "C" or "A" or "P" && Is(K.Underscore) ? Combination(new(K.Letter, word, token.Index, ConsumedEnd)) : SyntaxNode.Symbol(word, wordStart + 1, 1);
                if (word.Equals("Re", StringComparison.Ordinal) || word.Equals("Im", StringComparison.Ordinal)) return Apply(word.ToLowerInvariant(), token);
                if (FunctionCatalog.TryCanonical(word, out var canonical)) return Apply(canonical, token);
                throw Unsupported(new(K.Command, name + "{" + word + "}", token.Index, ConsumedEnd));
            case "begin": return Environment(token);
            default: throw Unsupported(token);
        }
    }
    private SyntaxNode Fenced(Token left)
    {
        var open = Take();
        string close; string? call;
        if (open.Kind == K.Operator && open.Text is "(" or "[") { close = open.Text == "(" ? ")" : "]"; call = null; }
        else if (open.Kind == K.Operator && open.Text == "|" || open.Kind == K.Command && open.Text == "lvert") { close = "|"; call = "Abs"; }
        else if (open.Kind == K.Command && open.Text is "lfloor" or "lceil") { close = open.Text == "lfloor" ? "rfloor" : "rceil"; call = open.Text == "lfloor" ? "floor" : "ceil"; }
        else if (open.Kind == K.Command && open.Text is "{" ) { close = "}"; call = null; }
        else if (open.Kind == K.Operator && open.Text == ".") { close = "."; call = null; }
        else throw SyntaxNode.Invalid(open.Index, open.End - open.Index);
        var body = Expression(0);
        Expect(K.Command, "right");
        var right = Take();
        bool matches = right.Text == close || close == "|" && right.Text == "rvert" || right.Text == ".";
        if (!matches) throw SyntaxNode.Invalid(right.Index, right.End - right.Index);
        return (call is null ? body : SyntaxNode.Call(call, body, left.Index)).WithSpan(left.Index, ConsumedEnd);
    }
    private SyntaxNode Apply(string function, Token token)
    {
        SyntaxNode? power = null, basis = null;
        while (Is(K.Caret) || Is(K.Underscore))
        {
            if (Take().Kind == K.Caret) power = Argument();
            else if (function == "log") basis = Argument();
            else throw Fail();
        }
        if (IsMinusOne(power) && Inverse.TryGetValue(function, out var inverse))
        { function = inverse; power = null; }
        SyntaxNode argument;
        if (Is(K.Operator, "(") || Is(K.Operator, "[") || IsCommand("left")) argument = Primary();
        else argument = Expression(25, argument: true);
        if (basis is not null) argument = SyntaxNode.Matrix(1, 2, [argument, basis], argument.Start).WithSpan(Math.Min(argument.Start, basis.Start), ConsumedEnd);
        var call = SyntaxNode.Call(function, argument, token.Index).WithSpan(token.Index, ConsumedEnd);
        return power is null ? call : SyntaxNode.Binary("^", call, power).WithSpan(token.Index, ConsumedEnd);
    }
    private SyntaxNode Environment(Token begin)
    {
        var name = Word();
        if (name is not ("matrix" or "pmatrix" or "bmatrix" or "vmatrix" or "smallmatrix")) throw Unsupported(new(K.Command, "begin{" + name + "}", begin.Index, ConsumedEnd));
        var rows = new List<List<SyntaxNode>> { new() };
        while (!IsCommand("end"))
        {
            if (Is(K.End)) throw Fail();
            if (Is(K.RowBreak)) { Take(); if (!IsCommand("end")) rows.Add([]); continue; }
            if (Is(K.Ampersand)) { Take(); continue; }
            // Statistics rows are written with X:/Y: labels; the labels carry no value.
            if (IsCommand("mathrm") && position + 3 < tokens.Count && tokens[position + 2].Text is "X" or "Y" && tokens[position + 3].Text == ":")
            {
                position += 5;
                continue;
            }
            rows[^1].Add(Expression(0));
            if (rows.Count > limits.MaxMatrixDimension || rows[^1].Count > limits.MaxMatrixDimension) throw new CalculationBudgetExceededException();
        }
        Take();
        if (Word() != name) throw Fail();
        int columns = rows[0].Count;
        if (columns == 0 || rows.Any(r => r.Count != columns)) throw SyntaxNode.Invalid(begin.Index, ConsumedEnd - begin.Index);
        var matrix = SyntaxNode.Matrix(rows.Count, columns, rows.SelectMany(r => r).ToArray(), begin.Index).WithSpan(begin.Index, ConsumedEnd);
        return name == "vmatrix" ? SyntaxNode.Call("Abs", matrix, begin.Index).WithSpan(begin.Index, ConsumedEnd) : matrix;
    }
    private void Tokenize()
    {
        var text = source;
        for (int i = 0; i < text.Length;)
        {
            session.Check();
            char c = text[i]; int start = i;
            if (char.IsWhiteSpace(c) || c == '~') { i++; continue; }
            if (c == '\\')
            {
                i++;
                if (i == text.Length) throw SyntaxNode.Invalid(start, 1);
                if (char.IsAsciiLetter(text[i])) while (i < text.Length && char.IsAsciiLetter(text[i])) i++;
                else i++;
                var name = text[(start + 1)..i];
                if (name == "\\") { tokens.Add(new(K.RowBreak, name, start, i)); continue; }
                if (Ignored.Contains(name)) continue;
                if (name == "text")
                {
                    while (i < text.Length && char.IsWhiteSpace(text[i])) i++;
                    if (i == text.Length || text[i] != '{') throw SyntaxNode.Invalid(start, i - start);
                    int close = text.IndexOf('}', i);
                    if (close < 0) throw SyntaxNode.Invalid(start, text.Length - start);
                    comments.Add(text[(i + 1)..close]); i = close + 1; continue;
                }
                tokens.Add(new(name is "{" or "}" ? K.Command : K.Command, name, start, i)); continue;
            }
            if (char.IsAsciiDigit(c) || c == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
            {
                bool point = false;
                for (; i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] == '.' && !point); i++) point |= text[i] == '.';
                tokens.Add(new(K.Number, text[start..i], start, i)); continue;
            }
            if (char.IsLetter(c)) { tokens.Add(new(K.Letter, c.ToString(), start, ++i)); continue; }
            K kind = c switch { '{' => K.Open, '}' => K.Close, '^' => K.Caret, '_' => K.Underscore, '&' => K.Ampersand, _ => K.Operator };
            if (kind == K.Operator && !"+-−*/!()[]|.:".Contains(c)) throw SyntaxNode.Invalid(start, 1);
            string op = c.ToString(); i++;
            if (c == '!' && i < text.Length && text[i] == '!') { op = "!!"; i++; }
            tokens.Add(new(kind, op == "−" ? "-" : op, start, i));
        }
        tokens.Add(new(K.End, "", text.Length, text.Length));
    }
}
