using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Naturplay.Handwriting;

/// <summary>What the shapes and the places of the marks on a page tell about the formula,
/// which a model that reads a picture may miss. A sign is only read where some mark could be
/// that sign: a slash needs a slanted line, a decimal point a dot. And a small symbol that
/// stands raised beside another is a superscript. A mark is one stroke of the pen or one
/// printed symbol.</summary>
public static class InkEvidence
{
    /// <summary>The signs that <see cref="Unwritten"/> decides on.</summary>
    public const string Signs = "/|!.=÷";
    /// <summary>Receives every symbol that is taken for a superscript, when reading is examined.</summary>
    internal static Action<string>? Trace;

    private sealed class Mark
    {
        public InkBounds Box;
        public bool Written, Dot, Bar, Upright, Slash;
    }

    private static List<Mark> Marks(InkPicture picture, int firstStroke, int firstMask, out double unit)
    {
        if (picture == null) throw new ArgumentNullException(nameof(picture));
        var marks = new List<Mark>();
        for (int i = 0; i < picture.Strokes.Count; i++)
        {
            var mark = new Mark { Box = picture.Strokes[i].Bounds, Written = i >= firstStroke };
            Shape(picture.Strokes[i], mark); marks.Add(mark);
        }
        for (int i = 0; i < picture.Masks.Count; i++)
        {
            var mark = new Mark { Box = picture.Masks[i].Place, Written = i >= firstMask };
            Shape(picture.Masks[i].Mask, picture.Masks[i].Place, mark); marks.Add(mark);
        }
        // The height of a digit: the middle one of the marks that are not flat.
        unit = 0;
        if (marks.Count == 0) return marks;
        double tallest = marks.Max(m => m.Box.Height);
        var heights = marks.Select(m => m.Box.Height).Where(h => h >= .3 * tallest).OrderBy(h => h).ToList();
        unit = heights[heights.Count / 2];
        foreach (var mark in marks) mark.Dot = Math.Max(mark.Box.Width, mark.Box.Height) <= .4 * unit;
        return marks;
    }

    // A stroke is a line when its path hardly strays from the straight way between its ends.
    private static void Shape(InkStroke stroke, Mark mark)
    {
        var points = stroke.Points;
        if (points.Count < 2) return;
        var from = points[0]; var to = points[^1];
        double dx = to.X - from.X, dy = to.Y - from.Y, chord = Math.Sqrt(dx * dx + dy * dy);
        if (chord < 1e-6 || chord < .85 * stroke.Length) return;
        double stray = 0;
        foreach (var p in points) stray = Math.Max(stray, Math.Abs((p.X - from.X) * dy - (p.Y - from.Y) * dx) / chord);
        if (stray > .15 * chord) return;
        Direct(mark, Math.Atan2(Math.Abs(dx), Math.Abs(dy)) * 180 / Math.PI, dx * dy < 0);
    }

    // A printed or scanned symbol is a line when its ink is long and thin.
    private static void Shape(InkMask mask, InkBounds place, Mark mark)
    {
        double sx = place.Width / mask.Width, sy = place.Height / mask.Height, weight = 0, mx = 0, my = 0;
        for (int y = 0; y < mask.Height; y++)
            for (int x = 0; x < mask.Width; x++)
            {
                int c = mask.Coverage[y * mask.Width + x];
                if (c < 48) continue;
                weight += c; mx += c * (x + .5) * sx; my += c * (y + .5) * sy;
            }
        if (weight <= 0) return;
        mx /= weight; my /= weight;
        double xx = 0, yy = 0, xy = 0;
        for (int y = 0; y < mask.Height; y++)
            for (int x = 0; x < mask.Width; x++)
            {
                int c = mask.Coverage[y * mask.Width + x];
                if (c < 48) continue;
                double px = (x + .5) * sx - mx, py = (y + .5) * sy - my;
                xx += c * px * px; yy += c * py * py; xy += c * px * py;
            }
        // The spread of the ink along its longer and its shorter axis.
        double mean = (xx + yy) / 2, half = Math.Sqrt((xx - yy) * (xx - yy) / 4 + xy * xy);
        double along = mean + half, across = Math.Max(0, mean - half);
        if (along <= 0 || Math.Sqrt(across / along) > .2) return;
        double direction = .5 * Math.Atan2(2 * xy, xx - yy);
        Direct(mark, 90 - Math.Abs(direction) * 180 / Math.PI, xy < 0);
    }

    /// <param name="angle">From the vertical, in degrees.</param>
    /// <param name="rising">Whether the line goes up to the right.</param>
    private static void Direct(Mark mark, double angle, bool rising)
    {
        mark.Upright = angle <= 25;
        mark.Bar = angle >= 65;
        mark.Slash = rising && angle >= 12 && angle <= 75;
    }

    /// <summary>The signs out of <see cref="Signs"/> that no mark of the page could be. The
    /// tests are generous: a sign is named only when nothing on the page has its shape.</summary>
    public static string Unwritten(InkPicture picture)
    {
        var marks = Marks(picture, 0, 0, out double unit);
        var dots = marks.Where(m => m.Dot).ToList();
        var bars = marks.Where(m => m.Bar && m.Box.Width >= .2 * unit).ToList();
        var uprights = marks.Where(m => m.Upright && m.Box.Height >= .35 * unit).ToList();
        var signs = new StringBuilder();
        if (!marks.Any(m => m.Slash && Math.Max(m.Box.Width, m.Box.Height) >= .5 * unit)) signs.Append('/');
        if (uprights.Count(m => m.Box.Height >= .6 * unit) < 2) signs.Append('|');
        // The dot of an exclamation mark lies under its line, not beside the foot of it.
        if (!uprights.Any(u => dots.Any(d => !ReferenceEquals(d, u)
            && d.Box.CenterX >= u.Box.Left - .25 * u.Box.Height && d.Box.CenterX <= u.Box.Right + .25 * u.Box.Height
            && d.Box.Top >= u.Box.Bottom - .05 * u.Box.Height && d.Box.Top - u.Box.Bottom <= .6 * u.Box.Height))) signs.Append('!');
        if (dots.Count == 0) signs.Append('.');
        // Two bars of about one length, one over the other.
        if (!bars.Any(a => bars.Any(b => !ReferenceEquals(a, b)
            && Math.Min(a.Box.Right, b.Box.Right) - Math.Max(a.Box.Left, b.Box.Left) >= .5 * Math.Min(a.Box.Width, b.Box.Width)
            && Math.Min(a.Box.Width, b.Box.Width) >= .4 * Math.Max(a.Box.Width, b.Box.Width)
            && Math.Abs(a.Box.CenterY - b.Box.CenterY) > 0 && Math.Abs(a.Box.CenterY - b.Box.CenterY) <= Math.Max(a.Box.Width, b.Box.Width)))) signs.Append('=');
        bool Beside(Mark dot, Mark bar, bool above) => !ReferenceEquals(dot, bar)
            && dot.Box.CenterX >= bar.Box.Left - .2 * bar.Box.Width && dot.Box.CenterX <= bar.Box.Right + .2 * bar.Box.Width
            && (above ? dot.Box.Bottom <= bar.Box.CenterY : dot.Box.Top >= bar.Box.CenterY)
            && Math.Abs(dot.Box.CenterY - bar.Box.CenterY) <= 1.2 * bar.Box.Width;
        if (!bars.Any(bar => dots.Any(d => Beside(d, bar, true)) && dots.Any(d => Beside(d, bar, false)))) signs.Append('÷');
        return signs.ToString();
    }

    /// <summary>How many superscripts were written: symbols that are small and stand raised
    /// beside the symbol before them. The following symbols of one superscript do not count
    /// again, and what stands over a fraction bar is a numerator. The count errs on the low side.</summary>
    /// <param name="firstStroke">The strokes from this one on were written; those before were on the page.</param>
    /// <param name="firstMask">The same for the printed symbols.</param>
    public static int Raised(InkPicture picture, int firstStroke = 0, int firstMask = 0)
    {
        var marks = Marks(picture, firstStroke, firstMask, out double unit);
        if (marks.Count < 2) return 0;
        // What encloses other marks is not a symbol of a row: a radical, with what stands under it.
        var covers = marks.Where(m => marks.Any(o => !ReferenceEquals(o, m) && m.Box.Left <= o.Box.Left && m.Box.Right >= o.Box.Right
            && m.Box.Top <= o.Box.Top && m.Box.Bottom >= o.Box.Bottom && m.Box.Width * m.Box.Height >= 2 * o.Box.Width * o.Box.Height)).ToList();
        var bars = marks.Where(m => m.Bar && !covers.Contains(m)).ToList();
        var parts = marks.Where(m => !m.Bar && !covers.Contains(m)).ToList();
        // The marks of one symbol share most of their width and nearly touch.
        var symbol = Enumerable.Range(0, parts.Count).ToArray();
        int Find(int i) { while (symbol[i] != i) i = symbol[i] = symbol[symbol[i]]; return i; }
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; j < parts.Count; j++)
            {
                var a = parts[i].Box; var b = parts[j].Box;
                double shared = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), apart = Math.Max(a.Top, b.Top) - Math.Min(a.Bottom, b.Bottom);
                if (shared >= .5 * Math.Min(a.Width, b.Width) && apart <= .3 * unit) symbol[Find(i)] = Find(j);
            }
        var symbols = Enumerable.Range(0, parts.Count).GroupBy(Find).Select(group => (
            Box: group.Select(i => parts[i].Box).Aggregate((a, b) => a.Union(b)),
            Written: group.Any(i => parts[i].Written), Dot: group.All(i => parts[i].Dot))).ToList();
        // The height of the larger symbols: an exponent is small against that as well.
        var sizes = symbols.Select(s => s.Box.Height).Where(h => h >= .3 * symbols.Max(s => s.Box.Height)).OrderBy(h => h).ToList();
        double size = sizes.Count > 0 ? sizes[sizes.Count * 3 / 4] : unit;
        // A fraction bar has symbols over it and under it. What stands over or under a bar
        // and what stands beside that bar are not neighbours.
        bool Spans(Mark bar, InkBounds box) => box.CenterX >= bar.Box.Left && box.CenterX <= bar.Box.Right;
        var fractions = bars.Where(bar => symbols.Any(s => Spans(bar, s.Box) && s.Box.CenterY < bar.Box.CenterY)
            && symbols.Any(s => Spans(bar, s.Box) && s.Box.CenterY > bar.Box.CenterY)).ToList();
        bool Apart(InkBounds a, InkBounds b) => fractions.Any(bar => Spans(bar, a) != Spans(bar, b));
        int raised = 0;
        foreach (var (box, written, dot) in symbols)
        {
            if (!written || dot) continue;
            // The index of a root stands over the hook of the radical.
            if (covers.Any(c => c.Box.Inflate(.3 * unit).Contains(box.CenterX, box.CenterY) && box.CenterX <= c.Box.Left + .5 * unit)) continue;
            // A numerator has its bar right under it.
            if (bars.Any(bar => bar.Box.Width >= .8 * box.Width && bar.Box.Top >= box.Bottom - .1 * box.Height && bar.Box.Top - box.Bottom <= box.Height
                && Math.Min(bar.Box.Right, box.Right) - Math.Max(bar.Box.Left, box.Left) >= .5 * box.Width)) continue;
            // The symbol before it: the nearest one that ends where this one begins, and beside which it stands.
            InkBounds? before = null;
            foreach (var other in symbols)
            {
                if (other.Dot || other.Box.Equals(box) || other.Box.Right > box.Left + .35 * box.Width) continue;
                if (other.Box.Bottom < box.Top || other.Box.Top > box.Bottom - .1 * other.Box.Height || box.Left - other.Box.Right > unit || Apart(box, other.Box)) continue;
                if (before == null || other.Box.Right > before.Value.Right) before = other.Box;
            }
            if (before is not { } beside) continue;
            if (box.Height <= .8 * size && box.Height <= .8 * beside.Height && box.Bottom <= beside.Top + .5 * beside.Height && box.CenterY <= beside.Top + .25 * beside.Height)
            {
                raised++;
                Trace?.Invoke($"raised {box.Left:0},{box.Top:0} {box.Width:0}x{box.Height:0} beside {beside.Left:0},{beside.Top:0} {beside.Width:0}x{beside.Height:0}");
            }
        }
        return raised;
    }
}
