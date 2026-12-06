namespace NaturplayMath.Text;

/// <summary>Naturplay is the calculator's linear syntax; TeX is the math subset of standard LaTeX.</summary>
public enum InputSyntax { Naturplay, Tex }
public enum SyntaxKind { Number, Symbol, Unary, Binary, Call, Matrix }

/// <summary>
/// An immutable parse tree shared by both input syntaxes. Calls use the calculator's function names (for example
/// Abs, arcsin, sinrad, arsh, E, Cov); binary operators are + - * / ^ mod nCr nPr yroot. Spans are UTF-16 offsets.
/// </summary>
public sealed class SyntaxNode
{
    public SyntaxKind Kind { get; }
    public string Text { get; }
    public IReadOnlyList<SyntaxNode> Children { get; }
    public int Rows { get; }
    public int Columns { get; }
    public int Start { get; }
    public int Length { get; }
    /// <summary>A product written by juxtaposition.</summary>
    public bool IsImplicit { get; }
    private SyntaxNode(SyntaxKind kind, string text, SyntaxNode[] children, int start, int length, int rows = 0, int columns = 0, bool implicitProduct = false)
    {
        Kind = kind; Text = text; Children = Array.AsReadOnly(children); Start = start; Length = length; Rows = rows; Columns = columns; IsImplicit = implicitProduct;
    }
    internal static SyntaxNode Number(string text, int start, int length) => new(SyntaxKind.Number, text, [], start, length);
    internal static SyntaxNode Symbol(string name, int start, int length) => new(SyntaxKind.Symbol, name, [], start, length);
    internal static SyntaxNode Unary(SyntaxNode operand, int start) => new(SyntaxKind.Unary, "-", [operand], start, 1);
    internal static SyntaxNode Binary(string operation, SyntaxNode left, SyntaxNode right, bool implicitProduct = false)
        => new(SyntaxKind.Binary, operation, [left, right], left.Start, right.Start + right.Length - left.Start, implicitProduct: implicitProduct);
    internal static SyntaxNode Call(string name, SyntaxNode argument, int start) => new(SyntaxKind.Call, name, [argument], start, 1);
    internal static SyntaxNode Matrix(int rows, int columns, IReadOnlyList<SyntaxNode> cells, int start)
        => new(SyntaxKind.Matrix, "", cells.ToArray(), start, 1, rows, columns);
    internal SyntaxNode WithSpan(int start, int end) => new(Kind, Text, Children.ToArray(), start, Math.Max(0, end - start), Rows, Columns, IsImplicit);
    internal static MathException Invalid(int start, int length) => new MathException(MathErrorCode.InvalidSyntax, "The expression is incomplete or invalid.").AtSource(start, Math.Max(0, length));
}

/// <summary>Source text with its parse tree. Comments do not affect the mathematical value.</summary>
public sealed record MathDocument(string Source, InputSyntax Syntax, SyntaxNode Root, IReadOnlyList<string> Comments);

/// <summary>Input limits applied before parsing; exceeding one is a calculation-limit error.</summary>
public sealed record ParseLimits(int MaxLength = 4096, int MaxDepth = 48, int MaxMatrixDimension = 32);
