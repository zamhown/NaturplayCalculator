using Naturplay.Handwriting;

namespace Naturplay.Handwriting.Evaluation;

// The public test formulas were written by other hands in the training data, so reading
// them proves little. Formulas the model cannot have seen are composed here: single
// handwritten symbols are cut out of the public samples and laid out the way handwriting
// is, with hand-like strokes for fraction bars, radicals and decimal points.

/// <summary>One handwritten symbol. Top and Bottom are measured from the axis of the line it
/// was written on; Unit is the height of a digit of that line.</summary>
internal sealed record Glyph(InkMask Mask, double Top, double Bottom, double Unit);

internal static class GlyphBank
{
    public static readonly Dictionary<string, List<Glyph>> Glyphs = new();

    // Roles: D full-size digit or tall letter (height reference), O operator (axis reference),
    // L lower-case letter, P parenthesis, S script-size symbol and X relation sign (not used).
    private static readonly (string Label, string[] Symbols, string Roles, bool Prefix)[] templates =
    {
        (@"30\times29x^{28}", new[] { "3", "0", "*", "2", "9", "x", "2", "8" }, "DDODDLSS", false),
        ("a+b+c+d+e", new[] { "a", "+", "b", "+", "c", "+", "d", "+", "e" }, "LODOLODOL", false),
        (@"(x^3-x^2-x)(2x-7)", new[] { "(", "x", "3", "-", "x", "2", "-", "x", ")", "(", "2", "x", "-", "7", ")" }, "PLSOLSOLPPDLODP", false),
        (@"1+\frac1{1!}+\frac1{2!}+\frac1{3!}+\frac1{4!}", new[] { "1", "+" }, "DO", true),
        (@"(47\times111)+85\geq5301", new[] { "(", "4", "7", "*", "1", "1", "1", ")", "+", "8", "5", "?", "5", "3", "0", "1" }, "PDDODDDPODDXDDDD", false),
        (@"7\times154\neq-1362", new[] { "7", "*", "1", "5", "4", "?", "-", "1", "3", "6", "2" }, "DODDDXODDDD", false),
        (@"10+67\leq77", new[] { "1", "0", "+", "6", "7", "?", "7", "7" }, "DDODDXDD", false),
        (@"78\pm5\times47", new[] { "7", "8", "?", "5", "*", "4", "7" }, "DDXDODD", false),
        (@"100\pm15\times16", new[] { "1", "0", "0", "?", "1", "5", "*", "1", "6" }, "DDDXDDODD", false),
        (@"32\pm12\times15", new[] { "3", "2", "?", "1", "2", "*", "1", "5" }, "DDXDDODD", false),
        (@"30-180+70\neq294", new[] { "3", "0", "-", "1", "8", "0", "+", "7", "0", "?", "2", "9", "4" }, "DDODDDODDXDDD", false),
        (@"0\pm145-35", new[] { "0", "?", "1", "4", "5", "-", "3", "5" }, "DXDDDODD", false),
    };

    private sealed class Group { public int Left, Top, Right, Bottom; public HashSet<int> Parts = new(); }

    private static List<Group> Segment(GrayImage image, int[] label)
    {
        int w = image.Width, h = image.Height; var gray = image.Pixels;
        var groups = new List<Group>();
        var stack = new Stack<int>();
        int next = 0;
        for (int start = 0; start < w * h; start++)
        {
            if (gray[start] >= 128 || label[start] != 0) continue;
            int id = ++next, area = 0;
            var group = new Group { Left = w, Top = h, Right = -1, Bottom = -1 };
            group.Parts.Add(id);
            label[start] = id; stack.Push(start);
            while (stack.Count > 0)
            {
                int at = stack.Pop(), x = at % w, y = at / w; area++;
                group.Left = Math.Min(group.Left, x); group.Right = Math.Max(group.Right, x);
                group.Top = Math.Min(group.Top, y); group.Bottom = Math.Max(group.Bottom, y);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy;
                        if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        int n = yy * w + xx;
                        if (gray[n] < 128 && label[n] == 0) { label[n] = id; stack.Push(n); }
                    }
            }
            if (area >= 6) groups.Add(group);
        }
        // Strokes of one symbol that do not touch (the dot of an exclamation mark) share
        // most of their horizontal extent.
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int i = 0; i < groups.Count && !merged; i++)
                for (int j = i + 1; j < groups.Count && !merged; j++)
                {
                    var a = groups[i]; var b = groups[j];
                    int overlap = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) + 1;
                    int narrow = Math.Min(a.Right - a.Left, b.Right - b.Left) + 1;
                    if (overlap * 2 <= narrow) continue;
                    a.Left = Math.Min(a.Left, b.Left); a.Right = Math.Max(a.Right, b.Right);
                    a.Top = Math.Min(a.Top, b.Top); a.Bottom = Math.Max(a.Bottom, b.Bottom);
                    a.Parts.UnionWith(b.Parts); groups.RemoveAt(j); merged = true;
                }
        }
        return groups.OrderBy(g => g.Left).ToList();
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    // A count that matches by accident (one symbol split, another two joined) would give
    // wrong labels: every symbol must also have the shape of what it is called.
    private static bool Plausible(string symbol, Group g, int[] label, int w, double unit)
    {
        double gw = g.Right - g.Left + 1, gh = g.Bottom - g.Top + 1, wide = gw / gh;
        double side = 0, mx = 0, my = 0; int middle = 0, all = 0, scanned = 0, doubled = 0;
        for (int y = g.Top; y <= g.Bottom; y++)
        {
            int runs = 0; bool on = false;
            for (int x = g.Left; x <= g.Right; x++)
            {
                bool ink = g.Parts.Contains(label[y * w + x]);
                if (ink && !on) runs++;
                on = ink;
                if (!ink) continue;
                mx += (x - g.Left) / gw; my += (y - g.Top) / gh; all++;
                // Where the ink of the middle rows lies: left for "(", right for ")".
                if (y >= g.Top + (int)(gh / 3) && y <= g.Bottom - (int)(gh / 3)) { side += (x - g.Left) / gw; middle++; }
            }
            // The lower third of a seven is one stroke.
            if (y >= g.Bottom - (int)(gh / 3)) { scanned++; if (runs >= 2) doubled++; }
        }
        side = middle == 0 ? .5 : side / middle; mx /= Math.Max(1, all); my /= Math.Max(1, all);
        return symbol switch
        {
            "-" => wide > 1.8 && gh < .4 * unit,
            "(" => wide < .6 && gh > .8 * unit && side < .42,
            ")" => wide < .6 && gh > .8 * unit && side > .58,
            "1" => wide < .75 && gh > .6 * unit,
            "7" => wide > .28 && wide < 1.6 && gh > .6 * unit && gh < 1.6 * unit && (double)doubled / Math.Max(1, scanned) < .3,
            "+" or "*" => wide > .5 && wide < 2 && gh < .95 * unit && mx > .36 && mx < .64 && my > .33 && my < .67,
            "x" or "a" or "c" or "e" => wide > .45 && wide < 2.6 && gh < 1.05 * unit,
            "b" or "d" => wide > .25 && wide < 1.4 && gh > .6 * unit,
            _ => wide > .28 && wide < 1.6 && gh > .6 * unit && gh < 1.6 * unit
        };
    }

    public static void Build(IEnumerable<(byte[] Png, string Label)> samples)
    {
        Glyphs.Clear();
        foreach (var (png, text) in samples)
        {
            string normalized = Latex.Normalize(text);
            var template = templates.FirstOrDefault(t => t.Label == normalized);
            if (template.Label == null) continue;
            var image = Png.Decode(png);
            int w = image.Width; var gray = image.Pixels;
            var label = new int[w * image.Height];
            var groups = Segment(image, label);
            if (template.Prefix ? groups.Count < 9 : groups.Count != template.Symbols.Length) continue;
            groups = groups.Take(template.Symbols.Length).ToList();
            double axis = Median(groups.Where((_, i) => template.Roles[i] == 'O').Select(g => (g.Top + g.Bottom) / 2.0));
            double unit = Median(groups.Where((_, i) => template.Roles[i] == 'D').Select(g => (double)(g.Bottom - g.Top + 1)));
            if (unit < 10) continue;
            bool used(int i) => template.Roles[i] != 'S' && template.Roles[i] != 'X';
            if (!Enumerable.Range(0, groups.Count).Where(used).All(i => Plausible(template.Symbols[i], groups[i], label, w, unit))) continue;
            for (int i = 0; i < groups.Count; i++)
            {
                if (!used(i)) continue;
                var g = groups[i];
                int gw = g.Right - g.Left + 1, gh = g.Bottom - g.Top + 1;
                var coverage = new byte[gw * gh];
                for (int y = 0; y < gh; y++)
                    for (int x = 0; x < gw; x++)
                    {
                        // Only the strokes of this symbol: a neighbour may reach into its box.
                        bool own = false;
                        for (int dy = -2; dy <= 2 && !own; dy++)
                            for (int dx = -2; dx <= 2 && !own; dx++)
                            {
                                int xx = x + g.Left + dx, yy = y + g.Top + dy;
                                if (xx >= 0 && yy >= 0 && xx < w && yy < image.Height && g.Parts.Contains(label[yy * w + xx])) own = true;
                            }
                        if (own) coverage[y * gw + x] = (byte)(255 - gray[(y + g.Top) * w + x + g.Left]);
                    }
                if (!Glyphs.TryGetValue(template.Symbols[i], out var list)) Glyphs[template.Symbols[i]] = list = new List<Glyph>();
                list.Add(new Glyph(new InkMask(coverage, gw, gh), g.Top - axis, g.Bottom + 1 - axis, unit));
            }
        }
    }

    public static string Summary => string.Join(" ", Glyphs.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "×" + p.Value.Count));
}

internal sealed class Composer
{
    public InkPicture Picture = new();
    public Random Random = new(1);
    /// <summary>The height of a digit.</summary>
    public double H = 64;
    public double Jitter(double amount) => (Random.NextDouble() * 2 - 1) * amount * H;

    /// <summary>A stroke drawn by hand: straight between its corners, but never quite.</summary>
    public void Stroke(bool hand, params (double X, double Y)[] corners)
    {
        var points = new List<InkPoint>();
        for (int i = 0; i < corners.Length; i++)
        {
            var (x, y) = corners[i];
            if (hand && i > 0)
            {
                var (px, py) = corners[i - 1];
                double length = Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py));
                int pieces = Math.Max(1, (int)(length / (.45 * H)));
                for (int k = 1; k < pieces; k++)
                {
                    double t = (double)k / pieces, nx = -(y - py) / length, ny = (x - px) / length, off = Jitter(.018);
                    points.Add(new InkPoint(px + (x - px) * t + nx * off, py + (y - py) * t + ny * off));
                }
            }
            points.Add(new InkPoint(x + (hand ? Jitter(.012) : 0), y + (hand ? Jitter(.012) : 0)));
        }
        Picture.Add(new InkStroke(points, (hand ? .058 : .05) * H));
    }
}

internal abstract class Node
{
    public double W, A, B;
    public abstract void Measure(Composer s);
    public abstract void Draw(Composer s, double x, double y);
}

/// <summary>One handwritten symbol out of the bank.</summary>
internal sealed class Ink : Node
{
    private readonly string symbol; private readonly double size; private Glyph glyph = null!;
    public Ink(string symbol, double size = 1) { this.symbol = symbol; this.size = size; }
    public override void Measure(Composer s)
    {
        var variants = GlyphBank.Glyphs[symbol];
        glyph = variants[s.Random.Next(variants.Count)];
        double scale = s.H * size * (1 + s.Jitter(.05) / s.H) / glyph.Unit, lift = s.Jitter(.03) * size;
        W = glyph.Mask.Width * scale; A = -glyph.Top * scale - lift; B = glyph.Bottom * scale + lift;
    }
    public override void Draw(Composer s, double x, double y) => s.Picture.Add(glyph.Mask, new InkBounds(x, y - A, x + W, y + B));
}

internal sealed class Row : Node
{
    private readonly Node[] items; private readonly double gap; private double[] gaps = null!;
    public Row(params Node[] items) : this(.16, items) { }
    public Row(double gap, params Node[] items) { this.items = items; this.gap = gap; }
    public override void Measure(Composer s)
    {
        gaps = new double[items.Length]; W = 0; A = B = 0;
        for (int i = 0; i < items.Length; i++)
        {
            items[i].Measure(s);
            gaps[i] = i == 0 ? 0 : gap * s.H + (items[i] is Ink ? s.Jitter(.04) : 0);
            W += gaps[i] + items[i].W; A = Math.Max(A, items[i].A); B = Math.Max(B, items[i].B);
        }
    }
    public override void Draw(Composer s, double x, double y)
    {
        for (int i = 0; i < items.Length; i++) { x += gaps[i]; items[i].Draw(s, x, y); x += items[i].W; }
    }
}

internal sealed class Frac : Node
{
    private readonly Node top, bottom; private double gap;
    public Frac(Node top, Node bottom) { this.top = top; this.bottom = bottom; }
    public override void Measure(Composer s)
    {
        top.Measure(s); bottom.Measure(s); gap = .2 * s.H;
        W = Math.Max(top.W, bottom.W) + .5 * s.H; A = gap + top.A + top.B; B = gap + bottom.A + bottom.B;
    }
    public override void Draw(Composer s, double x, double y)
    {
        s.Stroke(true, (x, y + s.Jitter(.03)), (x + W, y + s.Jitter(.03)));
        top.Draw(s, x + (W - top.W) / 2 + s.Jitter(.08), y - gap - top.B);
        bottom.Draw(s, x + (W - bottom.W) / 2 + s.Jitter(.08), y + gap + bottom.A);
    }
}

internal sealed class Sup : Node
{
    private readonly Node body, exponent;
    public Sup(Node body, Node exponent) { this.body = body; this.exponent = exponent; }
    public override void Measure(Composer s)
    {
        body.Measure(s); exponent.Measure(s);
        W = body.W + .06 * s.H + exponent.W; A = Math.Max(body.A, body.A * .8 + exponent.A); B = body.B;
    }
    public override void Draw(Composer s, double x, double y)
    {
        body.Draw(s, x, y);
        exponent.Draw(s, x + body.W + .06 * s.H, y - body.A * .8);
    }
}

internal sealed class Sqrt : Node
{
    private readonly Node inner;
    public Sqrt(Node inner) { this.inner = inner; }
    public override void Measure(Composer s)
    {
        inner.Measure(s);
        W = .6 * s.H + inner.W + .2 * s.H; A = inner.A + .22 * s.H; B = inner.B + .06 * s.H;
    }
    public override void Draw(Composer s, double x, double y)
    {
        double top = y - A + .04 * s.H;
        s.Stroke(true, (x + .02 * s.H, y + .08 * s.H), (x + .16 * s.H, y), (x + .32 * s.H, y + B - .04 * s.H), (x + .5 * s.H, top), (x + W, top - .03 * s.H));
        inner.Draw(s, x + .6 * s.H, y);
    }
}

/// <summary>An outlined square: how an empty place is shown to the model.</summary>
internal sealed class Box : Node
{
    public override void Measure(Composer s) { W = .62 * s.H; A = B = .34 * s.H; }
    public override void Draw(Composer s, double x, double y)
    {
        double l = x + .04 * s.H, r = x + W - .04 * s.H, t = y - A + .02 * s.H, b = y + B - .02 * s.H;
        s.Stroke(false, (l, t), (r, t), (r, b), (l, b), (l, t));
    }
}

/// <summary>A decimal point: a short dab of the pen on the baseline.</summary>
internal sealed class Dot : Node
{
    public override void Measure(Composer s) { W = .1 * s.H; A = 0; B = .5 * s.H; }
    public override void Draw(Composer s, double x, double y)
    {
        double cx = x + .05 * s.H, cy = y + .42 * s.H + s.Jitter(.02);
        s.Stroke(true, (cx - .012 * s.H, cy), (cx + .014 * s.H, cy + .012 * s.H));
    }
}

/// <summary>A composed formula with the LaTeX it stands for.</summary>
internal sealed record Scene(string Name, string Suite, Node Root, string Expected, string Letters = "ei")
{
    public InkPicture Compose()
    {
        var composer = new Composer { Random = new Random(Name.Aggregate(17, (seed, c) => seed * 31 + c)) };
        Root.Measure(composer);
        Root.Draw(composer, 0, Root.A);
        return composer.Picture;
    }
}

internal static class Scenes
{
    private static Node Hand(string text, double size = 1) =>
        text.Length == 1 ? new Ink(text, size) : new Row(text.Select(c => (Node)new Ink(c.ToString(), size)).ToArray());
    private static Node Dec(string text) => new Row(.1, text.Select(c => c == '.' ? (Node)new Dot() : new Ink(c.ToString())).ToArray());

    public static IEnumerable<Scene> Fixed()
    {
        yield return new("n01", "composed", Hand("93+28"), "93+28");
        yield return new("n02", "composed", Hand("30*82"), @"30\times82");
        yield return new("n03", "composed", Hand("209-38"), "209-38");
        yield return new("n04", "composed", Hand("7*8-19"), @"7\times8-19");
        yield return new("n05", "composed", new Frac(Hand("32"), Hand("89")), @"\frac{32}{89}");
        yield return new("n06", "composed", new Frac(Hand("3+2"), Hand("9")), @"\frac{3+2}{9}");
        yield return new("n07", "composed", new Row(new Frac(Hand("1"), Hand("2")), new Ink("+"), new Frac(Hand("3"), Hand("8"))), @"\frac{1}{2}+\frac{3}{8}");
        yield return new("n08", "composed", new Row(new Sup(Hand("9"), Hand("2", .6)), new Ink("+"), new Sup(Hand("8"), Hand("3", .6))), "9^{2}+8^{3}");
        yield return new("n09", "composed", Hand("(30+9)*2"), @"(30+9)\times2");
        yield return new("n10", "composed", Hand("28*(3+9)"), @"28\times(3+9)");
        yield return new("n11", "composed", new Sqrt(Hand("98")), @"\sqrt{98}");
        yield return new("n12", "composed", new Row(new Sqrt(Hand("2")), new Ink("+"), Hand("3")), @"\sqrt{2}+3");
        yield return new("n13", "composed", new Frac(new Sqrt(Hand("3")), Hand("2")), @"\frac{\sqrt{3}}{2}");
        yield return new("n14", "composed", new Sup(Hand("2"), Hand("30", .6)), "2^{30}");
        yield return new("n15", "composed", new Row(Hand("3*"), new Frac(Hand("2"), Hand("9"))), @"3\times\frac{2}{9}");
        yield return new("n16", "composed", new Frac(Hand("98"), Hand("3*2")), @"\frac{98}{3\times2}");
        yield return new("n17", "composed", new Sup(Hand("(1+2)"), Hand("2", .6)), "(1+2)^{2}");
        yield return new("n18", "composed", new Sqrt(new Row(Hand("9+"), new Frac(Hand("1"), Hand("2")))), @"\sqrt{9+\frac{1}{2}}");
        yield return new("n19", "composed", Hand("a*b-c"), @"a\timesb-c", "abc");
        yield return new("n20", "composed", new Row(Hand("12-"), new Sqrt(Hand("7"))), @"12-\sqrt{7}");
        yield return new("n21", "composed", new Row(new Frac(Hand("7"), Hand("8")), new Ink("*"), Hand("(2+3)")), @"\frac{7}{8}\times(2+3)");
        yield return new("n22", "composed", new Row(Hand("2*"), new Sup(Hand("3"), Hand("2", .6)), new Ink("-"), Hand("1")), @"2\times3^{2}-1");
        yield return new("n23", "composed", new Frac(Hand("1"), new Row(Hand("1+"), new Frac(Hand("1"), Hand("2")))), @"\frac{1}{1+\frac{1}{2}}");
        yield return new("n24", "composed", new Sqrt(new Row(new Sup(Hand("3"), Hand("2", .6)), new Ink("+"), new Sup(Hand("7"), Hand("2", .6)))), @"\sqrt{3^{2}+7^{2}}");

        yield return new("d01", "decimal", Dec("3.19+2.5"), "3.19+2.5");
        yield return new("d02", "decimal", Dec("0.5*8"), @"0.5\times8");
        yield return new("d03", "decimal", Dec("12.75-0.25"), "12.75-0.25");
        yield return new("d04", "decimal", new Frac(Dec("1.5"), Hand("2")), @"\frac{1.5}{2}");
        yield return new("d05", "decimal", new Sqrt(Dec("2.25")), @"\sqrt{2.25}");
        yield return new("d06", "decimal", Dec("(0.1+0.2)*3"), @"(0.1+0.2)\times3");
        yield return new("d07", "decimal", new Row(Dec("9.8*"), new Sup(Dec("1.2"), Hand("2", .6))), @"9.8\times1.2^{2}");
        yield return new("d08", "decimal", Dec("100.5-99.75"), "100.5-99.75");

        // An empty place is shown to the model as an outlined square.
        yield return new("q01", "box", new Frac(Hand("3"), new Box()), @"\frac{3}{\square}");
        yield return new("q02", "box", new Frac(new Box(), Hand("8")), @"\frac{\square}{8}");
        yield return new("q03", "box", new Sqrt(new Row(Hand("9+"), new Box())), @"\sqrt{9+\square}");
        yield return new("q04", "box", new Row(Hand("2+"), new Box()), @"2+\square");
        yield return new("q05", "box", new Row(Hand("7*"), new Sqrt(new Box())), @"7\times\sqrt{\square}");
        yield return new("q06", "box", new Row(new Frac(new Box(), new Box()), new Ink("-"), Hand("1")), @"\frac{\square}{\square}-1");
        yield return new("q07", "box", new Sup(Hand("3"), new Box()), @"3^{\square}");
        yield return new("q08", "box", new Row(new Ink("("), new Box(), new Ink(")"), new Ink("*"), Hand("2")), @"(\square)\times2");
    }

    // Random arithmetic: numbers, the four operations, fractions, roots, powers and
    // parentheses, nested up to two levels.
    private static (Node, string) Number(Random r, double size = 1, int most = 3)
    {
        int roll = r.Next(10), digits = Math.Min(most, roll < 5 ? 1 : roll < 8 ? 2 : 3);
        string text = "";
        for (int i = 0; i < digits; i++) text += (char)('0' + (i == 0 && digits > 1 ? 1 + r.Next(9) : r.Next(10)));
        return (Hand(text, size), text);
    }

    private static (Node, string) Term(Random r, int depth)
    {
        switch (depth == 0 ? 0 : r.Next(10))
        {
            case 4: case 5:
            {
                var (a, la) = Expression(r, depth - 1, 1 + r.Next(2)); var (b, lb) = Expression(r, depth - 1, 1 + r.Next(2));
                return (new Frac(a, b), @"\frac{" + la + "}{" + lb + "}");
            }
            case 6: { var (a, la) = Expression(r, depth - 1, 1 + r.Next(2)); return (new Sqrt(a), @"\sqrt{" + la + "}"); }
            case 7: { var (a, la) = Number(r, 1, 2); var (e, le) = Number(r, .6, 1); return (new Sup(a, e), la + "^{" + le + "}"); }
            case 8: { var (a, la) = Expression(r, depth - 1, 2); return (new Row(new Ink("("), a, new Ink(")")), "(" + la + ")"); }
            case 9:
            {
                var (a, la) = Expression(r, depth - 1, 2); var (e, le) = Number(r, .6, 1);
                return (new Sup(new Row(new Ink("("), a, new Ink(")")), e), "(" + la + ")^{" + le + "}");
            }
            default: return Number(r);
        }
    }

    private static (Node, string) Expression(Random r, int depth, int terms)
    {
        var nodes = new List<Node>(); var latex = new System.Text.StringBuilder();
        for (int i = 0; i < terms; i++)
        {
            if (i > 0) { string op = "+-*"[r.Next(3)].ToString(); nodes.Add(new Ink(op)); latex.Append(op == "*" ? @"\times " : op); }
            var (node, text) = Term(r, depth); nodes.Add(node); latex.Append(text);
        }
        return (nodes.Count == 1 ? nodes[0] : new Row(nodes.ToArray()), latex.ToString());
    }

    public static IEnumerable<Scene> Random(int count, int seed)
    {
        var random = new Random(seed);
        for (int i = 0; i < count; i++)
        {
            var (node, latex) = Expression(random, 2, 1 + random.Next(3));
            yield return new($"r{i:000}", "random", node, latex);
        }
    }
}
