namespace NaturplayMath.Text;

/// <summary>
/// The calculator's linear syntax. Juxtaposition (precedence 25) binds tighter than explicit * / mod nCr nPr (20)
/// and looser than ^ and yroot (30); a/2b is a/(2b). Single letters are variables, (a,b,,c,d) is a matrix,
/// ^T transposes and [text] is a comment.
/// </summary>
internal sealed class NaturplayParser
{
    private enum TokenKind { End, Number, Symbol, Function, Operator, Left, Right, Comma }
    private readonly record struct Token(TokenKind Kind, string Text, int Index, int End);
    private readonly List<Token> tokens = [];
    private readonly List<string> comments = [];
    private readonly ParseLimits limits;
    private readonly ComputationSession session;
    private int position, depth;
    private Token Current => tokens[position];
    private int ConsumedEnd => tokens[position - 1].End;
    private NaturplayParser(ParseLimits limits, ComputationSession session) { this.limits = limits; this.session = session; }

    internal static MathDocument Parse(string input, ParseLimits limits, ComputationSession session)
    {
        Validate(input, limits);
        var parser = new NaturplayParser(limits, session);
        parser.Tokenize(input);
        var root = parser.ParseExpression(0);
        if (parser.Current.Kind != TokenKind.End) throw parser.Fail();
        return new(input, InputSyntax.Naturplay, root, parser.comments.AsReadOnly());
    }
    private static void Validate(string input, ParseLimits limits)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (input.Length > limits.MaxLength) throw new CalculationBudgetExceededException();
        int depth = 0; bool comment = false, escaped = false;
        foreach (char c in input)
        {
            if (comment) { if (c == ']' && !escaped) comment = false; escaped = c == '\\' && !escaped; continue; }
            if (c == '[') comment = true;
            else if (c == '(' && ++depth > limits.MaxDepth) throw new CalculationBudgetExceededException();
            else if (c == ')') depth--;
        }
    }
    private MathException Fail() => SyntaxNode.Invalid(Current.Index, Current.End - Current.Index);
    private SyntaxNode ParseExpression(int minimum)
    {
        session.Check();
        if (++depth > 100) throw new CalculationBudgetExceededException();
        try
        {
            var token = Current;
            int start = token.Index;
            position++;
            SyntaxNode left = token.Kind switch
            {
                TokenKind.Number => SyntaxNode.Number(token.Text, token.Index, token.End - token.Index),
                TokenKind.Symbol => SyntaxNode.Symbol(token.Text, token.Index, token.End - token.Index),
                TokenKind.Operator when token.Text == "+" => ParseExpression(25),
                TokenKind.Operator when token.Text == "-" => SyntaxNode.Unary(ParseExpression(25), token.Index),
                TokenKind.Function => SyntaxNode.Call(token.Text, Current.Kind == TokenKind.Left ? ParseGroup(Advance()) : ParseExpression(30), token.Index),
                TokenKind.Left => ParseGroup(token.Index),
                _ => throw SyntaxNode.Invalid(token.Index, token.End - token.Index)
            };
            left = left.WithSpan(start, ConsumedEnd);
            while (Current.Kind != TokenKind.End)
            {
                session.Check();
                token = Current;
                if (token.Kind == TokenKind.Operator && token.Text is "!" or "!!")
                {
                    if (40 < minimum) break;
                    position++;
                    left = SyntaxNode.Call(token.Text == "!" ? "fact" : "dfact", left, token.Index).WithSpan(start, ConsumedEnd);
                    continue;
                }
                bool implicitProduct = token.Kind is TokenKind.Left or TokenKind.Symbol or TokenKind.Function or TokenKind.Number;
                string op = implicitProduct ? "*" : token.Kind == TokenKind.Operator ? token.Text : "";
                int precedence = implicitProduct ? 25 : op switch { "+" or "-" => 10, "^" or "yroot" => 30, "*" or "/" or "mod" or "nCr" or "nPr" => 20, _ => -1 };
                if (precedence < minimum) break;
                if (!implicitProduct) position++;
                var right = ParseExpression(precedence + (op == "^" ? 0 : 1));
                left = (op == "^" && right.Kind == SyntaxKind.Symbol && right.Text == "T"
                    ? SyntaxNode.Call("transpose", left, token.Index) : SyntaxNode.Binary(op, left, right, implicitProduct)).WithSpan(start, ConsumedEnd);
            }
            return left;
        }
        finally { depth--; }
    }
    private int Advance() => tokens[position++].Index;
    private SyntaxNode ParseGroup(int index)
    {
        var cells = new List<SyntaxNode> { ParseExpression(0) };
        int rows = 1, columns = 0, currentColumns = 1;
        bool matrix = false;
        while (Current.Kind == TokenKind.Comma)
        {
            matrix = true; position++;
            // A trailing comma distinguishes the one-cell matrix (2,) from a scalar group.
            if (Current.Kind == TokenKind.Right && cells.Count == 1) break;
            if (Current.Kind == TokenKind.Comma)
            {
                position++;
                if (columns == 0) columns = currentColumns;
                if (currentColumns != columns) throw Fail();
                rows++; currentColumns = 0;
            }
            cells.Add(ParseExpression(0)); currentColumns++;
            if (rows > limits.MaxMatrixDimension || currentColumns > limits.MaxMatrixDimension) throw new CalculationBudgetExceededException();
        }
        if (Current.Kind != TokenKind.Right) throw Fail();
        position++;
        if (!matrix) return cells[0].WithSpan(index, ConsumedEnd);
        if (columns == 0) columns = currentColumns;
        if (columns != currentColumns) throw Fail();
        return SyntaxNode.Matrix(rows, columns, cells, index).WithSpan(index, ConsumedEnd);
    }
    private static bool StartsWith(string text, int index, string token)
        => index + token.Length <= text.Length && string.Compare(text, index, token, 0, token.Length, StringComparison.OrdinalIgnoreCase) == 0;
    private void Tokenize(string text)
    {
        for (int i = 0; i < text.Length;)
        {
            session.Check();
            char c = text[i]; int start = i;
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '[')
            {
                i++; var comment = new System.Text.StringBuilder(); bool closed = false;
                while (i < text.Length)
                {
                    char ch = text[i++];
                    if (ch == ']') { closed = true; break; }
                    if (ch == '\\' && i < text.Length) ch = text[i++];
                    comment.Append(ch);
                }
                if (!closed) throw SyntaxNode.Invalid(start, text.Length - start);
                comments.Add(comment.ToString()); continue;
            }
            if (char.IsAsciiDigit(c) || c == '.')
            {
                bool digit = false, point = false;
                for (; i < text.Length && (char.IsAsciiDigit(text[i]) || text[i] == '.'); i++)
                {
                    if (text[i] == '.') { if (point) throw SyntaxNode.Invalid(i, 1); point = true; } else digit = true;
                }
                if (!digit) throw SyntaxNode.Invalid(start, i - start);
                if (i + 1 < text.Length && text[i] is 'e' or 'E')
                {
                    int exponent = i + 1;
                    if (text[exponent] is '+' or '-') exponent++;
                    if (exponent < text.Length && char.IsAsciiDigit(text[exponent])) for (i = exponent + 1; i < text.Length && char.IsAsciiDigit(text[i]); i++) { }
                }
                tokens.Add(new(TokenKind.Number, text[start..i], start, i)); continue;
            }
            if (c is '(' or ')' or ',') { tokens.Add(new(c == '(' ? TokenKind.Left : c == ')' ? TokenKind.Right : TokenKind.Comma, c.ToString(), i, ++i)); continue; }
            if ("+-*/^!×÷−".Contains(c))
            {
                string op = c switch { '×' => "*", '÷' => "/", '−' => "-", _ => c.ToString() }; i++;
                if (c == '!' && i < text.Length && text[i] == '!') { op = "!!"; i++; }
                tokens.Add(new(TokenKind.Operator, op, start, i)); continue;
            }
            if (c is '√' or 'ρ') { tokens.Add(new(TokenKind.Function, c == '√' ? "sqrt" : "rho", i, ++i)); continue; }
            var named = new[] { "yroot", "nCr", "nPr", "mod" }.FirstOrDefault(op => StartsWith(text, i, op));
            if (named is not null) { tokens.Add(new(TokenKind.Operator, named, i, i += named.Length)); continue; }
            var constant = new[] { "Ans", "pi" }.FirstOrDefault(name => StartsWith(text, i, name));
            if (constant is not null) { tokens.Add(new(TokenKind.Symbol, constant == "pi" ? "π" : "Ans", i, i += constant.Length)); continue; }
            var function = FunctionCatalog.Tokens.FirstOrDefault(name => StartsWith(text, i, name));
            if (function is not null) { tokens.Add(new(TokenKind.Function, FunctionCatalog.Canonical(function), i, i += function.Length)); continue; }
            int next = i + 1;
            while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
            if (c is 'E' or 'D' && next < text.Length && text[next] == '(') { tokens.Add(new(TokenKind.Function, c.ToString(), i, ++i)); continue; }
            if (char.IsLetter(c) || c is '☺' or '?') { tokens.Add(new(TokenKind.Symbol, c == '☺' ? "Ans" : c.ToString(), i, ++i)); continue; }
            throw SyntaxNode.Invalid(i, 1);
        }
        tokens.Add(new(TokenKind.End, "", text.Length, text.Length));
    }
}
