#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace NaturplayCalculator.Presentation.Layout;

/// <summary>How the writing page and the key instrument share the window.</summary>
public enum SurfacePosture { Portrait, Landscape, Slim }

/// <summary>A key's family. Modifier and Clear keys are controls that stand outside the cards.</summary>
public enum KeyGroup { Modifier, Clear, Function, Template, Constant, Digit, Structure, Arithmetic, Equals }

public readonly record struct LayoutRect(double X, double Y, double Width, double Height)
{
    private const double Epsilon = 1e-6;
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public bool IsInside(LayoutRect outer) => X >= outer.X - Epsilon && Y >= outer.Y - Epsilon
        && Right <= outer.Right + Epsilon && Bottom <= outer.Bottom + Epsilon;

    // Cells that only share an edge are adjacent, not overlapping.
    public bool Overlaps(LayoutRect other) => X < other.Right - Epsilon && other.X < Right - Epsilon
        && Y < other.Bottom - Epsilon && other.Y < Bottom - Epsilon;

    /// <summary>Rounds the edges, not the size, to a device-pixel grid, so cells
    /// that share an edge still share it after the host's layout rounding.</summary>
    public LayoutRect Snap(double pixelsPerUnit)
    {
        if (!(pixelsPerUnit > 0)) return this;
        double left = Grid(X, pixelsPerUnit), top = Grid(Y, pixelsPerUnit);
        return new LayoutRect(left, top, Math.Max(0, Grid(Right, pixelsPerUnit) - left), Math.Max(0, Grid(Bottom, pixelsPerUnit) - top));
    }

    // A hair of bias keeps two computations of one shared edge on the same pixel.
    private static double Grid(double value, double pixelsPerUnit) => Math.Floor(value * pixelsPerUnit + .5 + 1e-7) / pixelsPerUnit;
}

/// <summary>A key's hit cell in design units. Neighbouring cells abut; the host
/// draws the visible cap inset inside the cell, so the gap is still clickable.
/// Index addresses <see cref="ScientificKeypad"/> for functions and templates.</summary>
public sealed record KeySlot(KeyGroup Group, string Label, int Index, LayoutRect Bounds);

/// <summary>A card's tonal tier. The host gives each tone one fill.</summary>
public enum KeyTone { Function, Number, Operator }

/// <summary>A rounded card that carries one block of abutting key cells, in design units.
/// The control keys 2nd, ƒ, DEL and AC stand outside the cards.</summary>
public sealed record KeyCard(KeyTone Tone, LayoutRect Bounds);

/// <summary>
/// The single source of window geometry for the Mac surface. Every rectangle is
/// in design units below the native title bar; the host scales the surface by
/// <see cref="Scale"/>. The same named key families appear in every posture: only
/// their arrangement changes, and the page, not the keys, absorbs spare room.
/// </summary>
public sealed class SurfaceLayout
{
    public const double TitleBarHeight = 32, DesignHeight = 748, MinimumDesignWidth = 320;
    public const double DefaultWindowWidth = 500, DefaultWindowHeight = 780;
    public const double Margin = 10, ZoneGap = 8;
    /// <summary>Native width that holds every toolbar control, including the scope action.</summary>
    public const double MinimumToolbarWidth = 330;
    /// <summary>Largest key cell in points, apart from the double-width 0 and equals.
    /// A larger window leaves the instrument this size and gives the page the rest.</summary>
    public const double MaximumKeyWidth = 104, MaximumKeyHeight = 72;
    private const double BaseToolbarHeight = 38, MinimumRowPoints = 34;
    // Trigonometric, logarithmic and combinatorial rows of the full function table.
    private static readonly int[] CompactFunctions = { 0, 1, 2, 3, 4, 5, 9, 10, 11 };
    private static readonly string[] Constants = { "e", "π", "i" };
    // Symbolic calculation adds an unknown, x, to the constant row.
    private static readonly string[] SymbolicConstants = { "e", "π", "i", "x" };
    private static readonly string[][] DigitRows = { new[] { "7", "8", "9" }, new[] { "4", "5", "6" }, new[] { "1", "2", "3" } };
    private readonly List<KeySlot> keys = new();
    private readonly List<KeyCard> cards = new();

    private SurfaceLayout(SurfacePosture posture, double scale, double width, double height, bool symbolic)
    {
        Posture = posture; Scale = scale; Width = width; Height = height; Symbolic = symbolic;
    }

    public SurfacePosture Posture { get; }
    /// <summary>Symbolic calculation: the constant row also offers the unknown x.</summary>
    public bool Symbolic { get; }
    /// <summary>Window points per design unit.</summary>
    public double Scale { get; }
    public double Width { get; }
    public double Height { get; }
    /// <summary>The formula page, including its toolbar along the bottom edge.</summary>
    public LayoutRect Page { get; private set; }
    public LayoutRect Navigation { get; private set; }
    public IReadOnlyList<KeySlot> Keys => keys;
    /// <summary>The cards under the keys: one per block of functions, numbers or operators.</summary>
    public IReadOnlyList<KeyCard> Cards => cards;
    /// <summary>Converts a native point size to design units. Window chrome grows
    /// with a large window but never shrinks below its native size.</summary>
    public double ChromeScale => Math.Max(1, Scale) / Scale;
    /// <summary>Converts a key's base type size to design units: readable in a small
    /// window and growing gently in a large one. Each face still fits its own cap.</summary>
    public double TypeScale => Math.Clamp(Math.Sqrt(Scale), 1, 1.4) / Scale;
    /// <summary>Design units per native toolbar unit: chrome size, reduced only
    /// when the page is narrower than the complete native toolbar.</summary>
    public double ToolbarScale => ToolbarScaleFor(Page.Width);
    public double ToolbarHeight => BaseToolbarHeight * ToolbarScale;
    /// <summary>Multiplier for the formula's base type sizes.</summary>
    public double FormulaScale { get; private set; } = 1;

    public static SurfacePosture Classify(double windowWidth, double windowHeight)
    {
        var (width, height) = Normalize(windowWidth, windowHeight);
        if (width >= height * 4 / 3) return SurfacePosture.Landscape;
        return (height - TitleBarHeight) / 2 >= width ? SurfacePosture.Slim : SurfacePosture.Portrait;
    }

    /// <param name="posture">Keeps an existing posture, for example while an input
    /// method is composing; by default the window size selects it.</param>
    public static SurfaceLayout Compute(double windowWidth, double windowHeight, SurfacePosture? posture = null, bool symbolic = false)
    {
        var (width, height) = Normalize(windowWidth, windowHeight);
        double content = Math.Max(1, height - TitleBarHeight);
        double scale = Math.Max(.35, Math.Min(content / DesignHeight, Math.Max(1, width) / MinimumDesignWidth));
        var layout = new SurfaceLayout(posture ?? Classify(width, height), scale, width / scale, content / scale, symbolic);
        switch (layout.Posture)
        {
            case SurfacePosture.Landscape: layout.ArrangeLandscape(); break;
            case SurfacePosture.Slim: layout.ArrangeSlim(); break;
            default: layout.ArrangePortrait(); break;
        }
        return layout;
    }

    /// <summary>True when only the geometry differs, so existing keys can be moved.</summary>
    public bool HasSameKeys(SurfaceLayout other) => Posture == other.Posture && Symbolic == other.Symbolic && keys.Count == other.keys.Count
        && keys.Zip(other.keys).All(pair => pair.First.Group == pair.Second.Group
            && pair.First.Label == pair.Second.Label && pair.First.Index == pair.Second.Index);

    // Before the first layout pass Uno reports zero; use the launch window.
    private static (double Width, double Height) Normalize(double width, double height) =>
        (width > 0 ? width : DefaultWindowWidth, height > TitleBarHeight ? height : DefaultWindowHeight);

    /// <summary>
    /// Page above; functions, numbers and operators side by side below (4:5:4).
    /// The instrument height follows the width, so a narrow window keeps its keys
    /// in proportion and a wide one centers a bounded instrument.
    /// </summary>
    private void ArrangePortrait()
    {
        double instrument = Math.Clamp(Width * .84, Height * .455, Height * .62);
        double content = instrument - 4 - Margin;
        double header = HeaderHeight(content * .15, content * .25), body = content - header;
        if (body / 5 > MaximumKeyHeight / Scale)
        {
            body = 5 * MaximumKeyHeight / Scale;
            header = HeaderHeight(body * .15 / .85, body * .25 / .85);
            content = header + body; instrument = content + 4 + Margin;
        }
        Page = new LayoutRect(0, 0, Width, Height - instrument);
        double top = Height - instrument + 4;
        // Operators and the header keys are two units wide, the widest regular cells.
        double span = Math.Min(Math.Min(Width - 2 * Margin, content * 1.9), 13 * MaximumKeyWidth / (2 * Scale) + 2 * ZoneGap);
        double unit = (span - 2 * ZoneGap) / 13;
        double fx = (Width - span) / 2, fw = 4 * unit;
        double nx = fx + fw + ZoneGap, nw = 5 * unit;
        double ox = nx + nw + ZoneGap, ow = 4 * unit;
        double bodyTop = top + header, row = body / 5, slot = body / 7.3;

        AddRow(KeyGroup.Modifier, new[] { "2nd", "ƒ" }, fx, top, fw / 2, header);
        AddFunctions(Enumerable.Range(0, ScientificKeypad.Functions.Count), fx, bodyTop, fw / 3, row);
        Navigation = new LayoutRect(nx, top, nw, header);
        AddNumbers(nx, bodyTop, nw / 3, row, wideZero: false);
        AddRow(KeyGroup.Clear, new[] { "DEL", "AC" }, ox, top, ow / 2, header);
        AddRow(KeyGroup.Structure, new[] { "(", ")", "group" }, ox, bodyTop, ow / 3, slot);
        AddRow(KeyGroup.Arithmetic, new[] { "+", "−" }, ox, bodyTop + slot, ow / 2, slot);
        AddRow(KeyGroup.Arithmetic, new[] { "×", "÷" }, ox, bodyTop + 2 * slot, ow / 2, slot);
        AddTemplates(ox, bodyTop + 3 * slot, ow / 2, slot);
        Add(KeyGroup.Equals, "=", -1, ox, bodyTop + 6 * slot, ow, body - 6 * slot);
        AddCard(KeyTone.Function, fx, bodyTop, fw, body);
        AddCard(KeyTone.Number, nx, bodyTop, nw, body);
        AddCard(KeyTone.Operator, ox, bodyTop, ow, body);
        FormulaScale = ReadableFormula(1);
    }

    /// <summary>
    /// A full-height page beside one instrument shaped like a scientific calculator:
    /// the unchanged function and template tables above, the number pad below and
    /// a two-by-two equals key in the corner. Extra width goes to the page.
    /// </summary>
    private void ArrangeLandscape()
    {
        double content = Height - 2 * Margin;
        double header = HeaderHeight((content - 2 * ZoneGap) / 10.9 * .9, content * .2);
        double row = (content - 2 * ZoneGap - header) / 10;
        if (row > MaximumKeyHeight / Scale)
        {
            row = MaximumKeyHeight / Scale;
            header = HeaderHeight(row * .9, row * 2);
        }
        double key = Math.Min((Math.Clamp(Width * .4, 420, 540) - ZoneGap) / 5, MaximumKeyWidth / Scale);
        double span = 5 * key + ZoneGap, x = Width - Margin - span;
        // A bounded instrument floats at the middle of its column.
        double top = (Height - header - 10 * row - 2 * ZoneGap) / 2;
        double right = x + 3 * key + ZoneGap, upper = top + header + ZoneGap, lower = upper + 5 * row + ZoneGap;
        Page = new LayoutRect(0, 0, x - Margin, Height);

        AddRow(KeyGroup.Modifier, new[] { "2nd", "ƒ" }, x, top, key, header);
        Navigation = new LayoutRect(x + 2 * key, top, span - 2 * key, header);
        AddFunctions(Enumerable.Range(0, ScientificKeypad.Functions.Count), x, upper, key, row);
        AddTemplates(right, upper, key, row);
        AddRow(KeyGroup.Structure, new[] { "(", ")" }, right, upper + 3 * row, key, row);
        // The separator sits by the matrix and data keys that use it; the pad keeps a wide 0.
        AddRow(KeyGroup.Structure, new[] { ",", "group" }, right, upper + 4 * row, key, row);
        AddNumbers(x, lower, key, row, wideZero: true);
        AddRow(KeyGroup.Clear, new[] { "DEL", "AC" }, right, lower, key, row);
        AddRow(KeyGroup.Arithmetic, new[] { "+", "−" }, right, lower + row, key, row);
        AddRow(KeyGroup.Arithmetic, new[] { "×", "÷" }, right, lower + 2 * row, key, row);
        Add(KeyGroup.Equals, "=", -1, right, lower + 3 * row, 2 * key, 2 * row);
        AddCard(KeyTone.Function, x, upper, 3 * key, 5 * row);
        AddCard(KeyTone.Operator, right, upper, 2 * key, 5 * row);
        AddCard(KeyTone.Number, x, lower, 3 * key, 5 * row);
        AddCard(KeyTone.Operator, right, lower + row, 2 * key, 4 * row);
        FormulaScale = ReadableFormula(Math.Clamp(Page.Width / 560, 1, 1.25));
    }

    /// <summary>
    /// A phone-style stack: actions, navigation, the common functions with a
    /// template column, then digits with an operator column ending in equals.
    /// Percent, Ans and the remaining functions stay in the ƒ catalog.
    /// </summary>
    private void ArrangeSlim()
    {
        double floor = MinimumRowPoints / Scale, key = Math.Min((Width - 2 * Margin) / 4, MaximumKeyWidth / Scale), span = 4 * key;
        double row = Math.Min(Math.Clamp(key * .62, 34, 60), MaximumKeyHeight / Scale);
        double header = Math.Max(row * .85, floor), navigation = Math.Max(row * 1.05, floor);
        double page = Math.Max(Height * .25, BaseToolbarHeight * ToolbarScaleFor(Width) + 120);
        double fit = (Height - page - 3 * ZoneGap - Margin - header - navigation) / 9;
        if (fit < row)
        {
            row = fit;
            header = Math.Max(row * .85, floor); navigation = Math.Max(row * 1.05, floor);
        }
        double top = Height - (header + navigation + 9 * row + 3 * ZoneGap + Margin);
        double x = (Width - span) / 2, column = x + 3 * key;
        double navigationTop = top + header + ZoneGap, functionTop = navigationTop + navigation + ZoneGap;
        double numberTop = functionTop + 4 * row + ZoneGap;
        Page = new LayoutRect(0, 0, Width, top);

        AddRow(KeyGroup.Modifier, new[] { "2nd", "ƒ" }, x, top, key, header);
        AddRow(KeyGroup.Clear, new[] { "DEL", "AC" }, x + 2 * key, top, key, header);
        Navigation = new LayoutRect(x, navigationTop, span, navigation);
        AddFunctions(CompactFunctions, x, functionTop, key, row);
        for (int i = 0; i < 4; i++)
            Add(KeyGroup.Template, ScientificKeypad.Templates[i].First.Operation, i, column, functionTop + i * row, key, row);
        AddRow(KeyGroup.Structure, new[] { "(", ")", "group" }, x, functionTop + 3 * row, key, row);
        AddNumbers(x, numberTop, key, row, wideZero: false);
        string[] operators = { "÷", "×", "−", "+" };
        for (int i = 0; i < operators.Length; i++)
            Add(KeyGroup.Arithmetic, operators[i], -1, column, numberTop + i * row, key, row);
        Add(KeyGroup.Equals, "=", -1, column, numberTop + 4 * row, key, row);
        AddCard(KeyTone.Function, x, functionTop, span, 4 * row);
        AddCard(KeyTone.Number, x, numberTop, span, 5 * row);
        FormulaScale = ReadableFormula(1);
    }

    private double ToolbarScaleFor(double pageWidth) => Math.Min(ChromeScale, pageWidth / MinimumToolbarWidth);

    // Shared header rows (2nd, ƒ, navigation, DEL, AC) keep a native minimum.
    private double HeaderHeight(double proportional, double maximum) =>
        Math.Min(Math.Max(proportional, MinimumRowPoints / Scale), maximum);

    // A small window keeps the editable formula at a readable native size.
    private double ReadableFormula(double factor) => factor * Math.Max(1, .72 / Scale);

    private void AddNumbers(double x, double y, double width, double row, bool wideZero)
    {
        // The constants always span exactly the three digit columns below them.
        var constants = Symbolic ? SymbolicConstants : Constants;
        AddRow(KeyGroup.Constant, constants, x, y, 3 * width / constants.Length, row);
        for (int i = 0; i < DigitRows.Length; i++) AddRow(KeyGroup.Digit, DigitRows[i], x, y + (i + 1) * row, width, row);
        if (!wideZero) { AddRow(KeyGroup.Digit, new[] { ",", "0", "." }, x, y + 4 * row, width, row); return; }
        Add(KeyGroup.Digit, "0", -1, x, y + 4 * row, 2 * width, row);
        Add(KeyGroup.Digit, ".", -1, x + 2 * width, y + 4 * row, width, row);
    }

    private void AddFunctions(IEnumerable<int> indices, double x, double y, double width, double row)
    {
        int position = 0;
        foreach (int index in indices)
        {
            Add(KeyGroup.Function, ScientificKeypad.Functions[index].First.Operation, index,
                x + position % 3 * width, y + position / 3 * row, width, row);
            position++;
        }
    }

    private void AddTemplates(double x, double y, double width, double row)
    {
        for (int i = 0; i < ScientificKeypad.Templates.Count; i++)
            Add(KeyGroup.Template, ScientificKeypad.Templates[i].First.Operation, i, x + i % 2 * width, y + i / 2 * row, width, row);
    }

    private void AddRow(KeyGroup group, IReadOnlyList<string> labels, double x, double y, double width, double height)
    {
        for (int i = 0; i < labels.Count; i++) Add(group, labels[i], -1, x + i * width, y, width, height);
    }

    private void AddCard(KeyTone tone, double x, double y, double width, double height) =>
        cards.Add(new KeyCard(tone, new LayoutRect(x, y, width, height)));

    private void Add(KeyGroup group, string label, int index, double x, double y, double width, double height) =>
        keys.Add(new KeySlot(group, label, index, new LayoutRect(x, y, width, height)));
}
