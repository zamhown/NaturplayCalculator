#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;
using NaturplayCalculator.Model;

namespace NaturplayCalculator.Presentation.Handwriting;

/// <summary>The formula on the page when the pen is put down. The layout is in page units,
/// with its origin at (<see cref="OriginX"/>, <see cref="OriginY"/>).</summary>
public sealed class HandwritingPage
{
    public TexRenderResult? Layout { get; init; }
    public double OriginX { get; init; }
    public double OriginY { get; init; }
    /// <summary>The letters that are variables or constants in the current mode.</summary>
    public string Letters { get; init; } = "ei";
}

/// <param name="Success">Whether the page could be read into a formula the calculator stores.</param>
/// <param name="Source">That formula; unchanged meaning aside, it is what the keypad would have written.</param>
/// <param name="Evaluate">Whether an equals sign was written at the end.</param>
/// <param name="Ink">The strokes that were writing, as opposed to crossing out.</param>
/// <param name="Erased">The printed symbols that were crossed out or written over.</param>
public sealed record HandwritingReading(bool Success, string Source, bool Evaluate, IReadOnlyList<InkStroke> Ink,
    IReadOnlyList<TexDrawCommand> Erased, RecognitionResult? Recognition)
{
    /// <summary>The other formulas the page may be, for the writer to pick from, likeliest first.</summary>
    public IReadOnlyList<string> Alternatives { get; init; } = Array.Empty<string>();
    public bool Unwritable { get; init; }
}

/// <summary>Reads what was written by hand, together with the formula already on the page,
/// into the formula the calculator stores. The whole page is read anew each time: the
/// printed formula is drawn for the model as it stands, less what the new strokes cross
/// out or write over, with an outlined square in every empty place.</summary>
public static class HandwritingReader
{
    public delegate RecognitionResult Recognizer(InkPicture picture, RecognitionRequest request);

    /// <param name="alsoWritten">Adds writing that exists as a picture rather than as strokes: scanned handwriting, when reading is measured.</param>
    /// <param name="also">How many other readings to give beside the chosen one. They take longer to find.</param>
    public static HandwritingReading Read(HandwritingPage page, IReadOnlyList<InkStroke> strokes, Recognizer recognize, Action<InkPicture>? alsoWritten = null, int also = 0)
    {
        var layout = page.Layout;
        InkBounds On(TexRect r) => new(page.OriginX + r.X, page.OriginY + r.Y, page.OriginX + r.Right, page.OriginY + r.Bottom);
        var glyphs = layout?.Commands.Where(c => c.Kind == TexDrawKind.Glyph).ToList() ?? new List<TexDrawCommand>();
        var erased = new HashSet<TexDrawCommand>();
        var ink = new List<InkStroke>();
        foreach (var stroke in strokes)
        {
            var crossed = glyphs.Where(glyph => RunsThrough(stroke, Body(On(glyph.Bounds)))).ToList();
            foreach (var glyph in crossed) erased.Add(glyph);
            // A line or a scribble through printed symbols crosses them out; anything else
            // drawn over them is written in their place.
            if (crossed.Count == 0 || !IsCrossingOut(stroke)) ink.Add(stroke);
        }
        var kept = glyphs.Where(glyph => !erased.Contains(glyph)).ToList();
        if (ink.Count == 0 && kept.Count == 0 && alsoWritten == null)
            return new HandwritingReading(true, "", false, ink, erased.ToList(), null);
        if (layout != null && erased.Count == 0 && !CanWrite(layout.Document.Source, page.Letters))
            return new HandwritingReading(false, "", false, ink, erased.ToList(), null) { Unwritable = true };

        var picture = new InkPicture();
        if (layout != null)
            TypesetInk.Add(picture, layout, page.OriginX, page.OriginY, 1, command => command.Kind != TexDrawKind.Glyph || !erased.Contains(command),
                // A place that is being written into is no longer empty.
                slot => !ink.Any(stroke => On(slot.Bounds).Inflate(slot.Bounds.Height * .35).Contains(stroke.Bounds.CenterX, stroke.Bounds.CenterY)));
        foreach (var square in MissingHalves(ink, kept.Select(glyph => On(glyph.Bounds)).ToList())) picture.Add(square);
        // What follows was written; what came before stood on the page.
        int firstStroke = picture.Strokes.Count, firstMask = picture.Masks.Count;
        foreach (var stroke in ink) picture.Add(stroke);
        alsoWritten?.Invoke(picture);

        var symbols = kept.Select(glyph => glyph.Text).ToList();
        string printed = string.Concat(symbols);
        // A sign is only read where some mark could be it, or where it stands in print.
        string forbidden = string.Concat(InkEvidence.Unwritten(picture).Where(sign =>
            !printed.Contains(sign) && !(sign == '|' && printed.Contains('∣')) && !(sign == '/' && printed.Contains('∕'))));
        // The superscripts the reading should have: those of the print that was left alone,
        // and the small symbols that were written raised beside another.
        int superscripts = (erased.Count == 0 && layout != null ? layout.Document.Source.Count(c => c == '^') : 0)
            + InkEvidence.Raised(picture, firstStroke, firstMask);
        var read = new Dictionary<string, (string Source, bool Evaluate)>();
        var recognition = recognize(picture, new RecognitionRequest
        {
            Letters = page.Letters, Forbidden = forbidden, Superscripts = superscripts, Also = also,
            Accept = latex =>
            {
                if (read.ContainsKey(latex)) return true;
                if (!TryInterpret(latex, symbols, out string source, out bool equals)) return false;
                read[latex] = (source, equals);
                return true;
            }
        });
        if (!recognition.Accepted || !read.TryGetValue(recognition.Best.Latex, out var best))
            return new HandwritingReading(false, "", false, ink, erased.ToList(), recognition);
        // The other readings as formulas. The same formula written another way is not another one.
        var shown = new HashSet<string> { ExpressionPreview.ToTex(best.Source) ?? best.Source };
        var others = new List<string>();
        foreach (var candidate in recognition.Candidates.Skip(1))
            if (others.Count < also && read.TryGetValue(candidate.Latex, out var other) && shown.Add(ExpressionPreview.ToTex(other.Source) ?? other.Source))
                others.Add(other.Source);
        return new HandwritingReading(true, best.Source, best.Evaluate, ink, erased.ToList(), recognition) { Alternatives = others };
    }

    public static bool CanWrite(string latex, string letters)
    {
        const string name = @"\operatorname{";
        string text = latex.Replace(@"\phantom{0}", @"\square ");
        for (int at; (at = text.IndexOf(name, StringComparison.Ordinal)) >= 0;)
        {
            int end = text.IndexOf('}', at);
            if (end < 0) return false;
            text = text[..at] + @"\" + text[(at + name.Length)..end] + " " + text[(end + 1)..];
        }
        return LatexGrammar.Start(letters).TryAppend(text, out var written) && written.CanEnd;
    }

    public static bool TryInterpret(string latex, string printed, out string source, out bool evaluate) =>
        TryInterpret(latex, printed.Select(symbol => symbol.ToString()).ToList(), out source, out evaluate);

    /// <summary>Turns the LaTeX the model wrote into the formula the calculator stores.
    /// False when the calculator cannot read it, or when a symbol that was printed on the
    /// page and left alone is missing from it: reading must not change what was not touched.</summary>
    public static bool TryInterpret(string latex, IReadOnlyList<string> printed, out string source, out bool evaluate)
    {
        source = ""; evaluate = false;
        latex = latex.Trim();
        if (latex.EndsWith('=')) { evaluate = true; latex = latex[..^1].TrimEnd(); }
        if (latex.Length == 0 || latex.Contains('=')) return false;
        // Bars come in pairs: the first opens an absolute value and the next closes it.
        var text = new StringBuilder(); bool open = false;
        for (int i = 0; i < latex.Length; i++)
        {
            bool bare = latex[i] == '|' && !(i >= 5 && latex.AsSpan(0, i).TrimEnd().EndsWith(@"\left")) && !(i >= 6 && latex.AsSpan(0, i).TrimEnd().EndsWith(@"\right"));
            if (bare) { text.Append(open ? @"\right|" : @"\left|"); open = !open; }
            else text.Append(latex[i]);
        }
        if (open) return false;
        if (!TexSourceReader.TryRead(text.ToString().Replace(@"\Box", @"\square"), out source) || source.Trim().Length == 0) return false;
        try
        {
            var formula = ExpressionPreview.Create(source, true).Formula;
            var shown = new TexLayoutEngine().Render(formula.Latex).Commands.Where(c => c.Kind == TexDrawKind.Glyph).Select(c => c.Text).ToList();
            int at = 0;
            foreach (string symbol in printed)
            {
                at = shown.IndexOf(symbol, at) + 1;
                if (at == 0) return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is MathException or TexParseException or FormatException or ArgumentException) { return false; }
    }

    // The body of a printed symbol: its middle, where a neighbour's exponent, a bar under
    // it or a parenthesis around it does not reach.
    private static InkBounds Body(InkBounds glyph) => new(glyph.Left + glyph.Width * .15, glyph.Top + glyph.Height * .3,
        glyph.Right - glyph.Width * .15, glyph.Bottom - glyph.Height * .25);

    private static bool RunsThrough(InkStroke stroke, InkBounds body)
    {
        double inside = 0;
        for (int i = 1; i < stroke.Points.Count; i++)
        {
            var a = stroke.Points[i - 1]; var b = stroke.Points[i];
            if (body.Contains((a.X + b.X) / 2, (a.Y + b.Y) / 2)) inside += Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        }
        return inside >= .6 * body.Width;
    }

    private static bool IsCrossingOut(InkStroke stroke)
    {
        var first = stroke.Points[0]; var last = stroke.Points[^1];
        double dx = Math.Abs(last.X - first.X), dy = Math.Abs(last.Y - first.Y), chord = Math.Sqrt(dx * dx + dy * dy);
        double diagonal = Math.Sqrt(stroke.Bounds.Width * stroke.Bounds.Width + stroke.Bounds.Height * stroke.Bounds.Height);
        // One line across, or a scribble back and forth.
        return chord >= .8 * stroke.Length && dy <= .35 * dx || stroke.Length >= 2.5 * diagonal;
    }

    private static bool IsBar(InkStroke stroke)
    {
        var first = stroke.Points[0]; var last = stroke.Points[^1];
        double dx = Math.Abs(last.X - first.X), dy = Math.Abs(last.Y - first.Y);
        return stroke.Points.Count > 1 && dx > 0 && dy <= .2 * dx && Math.Sqrt(dx * dx + dy * dy) >= .9 * stroke.Length;
    }

    // A fraction bar with writing on one side only is half a fraction. The model would take
    // it for an underline; an outlined square on the bare side shows it the empty place.
    private static IEnumerable<InkStroke> MissingHalves(IReadOnlyList<InkStroke> ink, IReadOnlyList<InkBounds> printed)
    {
        foreach (var bar in ink.Where(IsBar))
        {
            var box = bar.Bounds;
            var others = ink.Where(stroke => !ReferenceEquals(stroke, bar)).Select(stroke => stroke.Bounds).Concat(printed).ToList();
            // What stands over or under the bar: within its width, and close to it.
            bool Beside(InkBounds item, bool above) => item.Left >= box.Left - box.Width * .15 && item.Right <= box.Right + box.Width * .15
                && (above ? item.Bottom <= box.CenterY && box.Top - item.Bottom <= Math.Max(item.Height * .6, box.Width * .2)
                    : item.Top >= box.CenterY && item.Top - box.Bottom <= Math.Max(item.Height * .6, box.Width * .2));
            var over = others.Where(item => Beside(item, true)).ToList(); var under = others.Where(item => Beside(item, false)).ToList();
            if (over.Count == 0 == (under.Count == 0)) continue;
            var written = over.Count > 0 ? over : under;
            double height = Math.Clamp(written.Max(item => item.Bottom) - written.Min(item => item.Top), box.Width * .3, box.Width * 1.2), gap = height * .3;
            double top = over.Count > 0 ? box.Bottom + gap : box.Top - gap - height;
            foreach (var stroke in TypesetInk.Square(new InkBounds(box.CenterX - height / 2, top, box.CenterX + height / 2, top + height))) yield return stroke;
        }
    }
}
