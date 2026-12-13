#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Naturplay.Handwriting;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Animation;

namespace NaturplayCalculator.Presentation.Handwriting;

/// <summary>Where a typeset formula stands on the page it was written on.</summary>
/// <param name="FontSize">The size it is set in.</param>
/// <param name="X">The origin of its layout on the page.</param>
public readonly record struct FormulaPlacement(double FontSize, double X, double Y);

public static class HandwritingPlacement
{
    /// <summary>Everything a layout draws, its empty places included.</summary>
    public static InkBounds InkBox(TexRenderResult layout)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        void Include(double x, double y) { left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
        foreach (var command in layout.Commands)
        {
            if (command.Kind is TexDrawKind.Polyline or TexDrawKind.CubicCurve) foreach (var point in command.Points) Include(point.X, point.Y);
            else { Include(command.Bounds.X, command.Bounds.Y); Include(command.Bounds.Right, command.Bounds.Bottom); }
        }
        foreach (var slot in layout.Regions.Where(r => r.IsEmptySlot)) { Include(slot.Bounds.X, slot.Bounds.Y); Include(slot.Bounds.Right, slot.Bounds.Bottom); }
        return right < left ? new InkBounds(0, 0, layout.Width, layout.Height) : new InkBounds(left, top, right, bottom);
    }

    /// <summary>Where a formula from the keys begins on the screen, and how: so far from the
    /// left edge of the paper that shows, at this part of its height, in a type this much
    /// larger than the base size. On a tall paper the formula stands no further above the
    /// foot than so many times its type, next to the strip that holds its result. The baseline
    /// lies under that line by this part of the type: the middle of a digit is on the line.</summary>
    public const double HomeLeft = 24, HomeHeight = .45, HomeScale = 1.3, HomeDepth = 4, HomeBaseline = .28;

    /// <summary>The height on the sheet at which a formula from the keys stands.</summary>
    /// <param name="size">The base size of the type.</param>
    /// <param name="height">The height of the paper that shows while a formula is written.</param>
    /// <param name="top">The height of what lies over the top of the paper.</param>
    public static double HomeLine(double size, double height, double top) =>
        Math.Max(top + (height - top) * HomeHeight, height - HomeDepth * size * HomeScale);

    /// <summary>Sets a formula that was not written by hand: at the left of the paper that
    /// shows, wherever the view is, and always in the same type and on the same baseline, so
    /// that one formula after another stands on one line whatever it holds. A long formula
    /// is not set smaller for its length: showing it is the part of the view.</summary>
    /// <param name="layout">The formula laid out in the type it is set in, <paramref name="size"/> times <see cref="HomeScale"/>.</param>
    /// <param name="size">The base size of the type.</param>
    public static FormulaPlacement Home(TexRenderResult layout, double size, SheetView view, double height, double top)
    {
        double type = size * HomeScale;
        double x = (HomeLeft - view.X) / view.Scale, baseline = (HomeLine(size, height, top) - view.Y) / view.Scale + HomeBaseline * type;
        return new FormulaPlacement(type, x - InkBox(layout).Left, baseline - layout.Baseline);
    }

    /// <summary>The place of a formula after it was typed into: its left end and its baseline
    /// stay where they were, so that what stood there does not move as a fraction is added.</summary>
    /// <param name="before">The formula as it stood, laid out in the type of the placement.</param>
    /// <param name="after">The formula as it is now, in the same type.</param>
    public static FormulaPlacement Keep(FormulaPlacement placement, TexRenderResult before, TexRenderResult after) =>
        placement with { Y = placement.Y + before.Baseline - after.Baseline };

    /// <summary>Sets the formula where it was written and as large as it was written, so that
    /// the hand can go on beside it: its height is that of the writing, within limits, and
    /// no larger than fits the room it is given. It is not moved into that room: the paper
    /// has no edges, and bringing the formula into sight is the part of the view
    /// (<see cref="SheetLayout.Reveal"/>).</summary>
    /// <param name="layout">The formula laid out at <paramref name="size"/>.</param>
    /// <param name="written">What the formula replaces: the ink, and the formula that stood there.</param>
    /// <param name="roomWidth">The paper that shows, less its margins; unlimited where the writer looks closely at a part.</param>
    public static FormulaPlacement Place(TexRenderResult layout, double size, InkBounds written,
        double roomWidth = double.PositiveInfinity, double roomHeight = double.PositiveInfinity)
    {
        var box = InkBox(layout);
        double scale = Math.Clamp(written.Height / Math.Max(1, box.Height), .75, 3.2);
        scale = Math.Min(scale, Math.Min(roomWidth / Math.Max(1, box.Width), roomHeight / Math.Max(1, box.Height)));
        scale = Math.Max(scale, .4);
        return new FormulaPlacement(size * scale, written.Left - box.Left * scale, written.CenterY - box.Height * scale / 2 - box.Top * scale);
    }
}

/// <summary>The change from handwriting to print: every stroke shrinks into the printed
/// symbol nearest to it and fades, while that symbol grows out of the strokes. Symbols that
/// were on the page before move to their new places as in any other edit.</summary>
public static class InkMorph
{
    public const double DurationMilliseconds = 320;
    /// <summary>What marks a drawing as a stroke of the pen, which is drawn with round ends.</summary>
    public const string InkText = "ink";

    /// <param name="before">The formula that stood on the page, in the coordinates of <paramref name="after"/>; null for an empty page.</param>
    /// <param name="ink">The strokes that were writing, in the same coordinates.</param>
    public static FormulaTransition Create(FormulaFrame? before, FormulaFrame after, IReadOnlyList<InkStroke> ink)
    {
        var moves = new FormulaTransition(before ?? new FormulaFrame(after.Width, after.Height, Array.Empty<FormulaDrawing>()), after).Pairs.ToList();
        // The symbols that are new are what the strokes turned into.
        var born = Enumerable.Range(0, moves.Count).Where(i => moves[i].From.Opacity <= .001 && moves[i].To.Opacity > .001 && !moves[i].To.IsSlot).ToList();
        var drawn = new List<int>[moves.Count];
        var strokes = ink.Select(stroke => (Stroke: stroke, Target: born.Count == 0 ? -1 : born.MinBy(i => Distance(stroke.Bounds, Box(moves[i].To))))).ToList();
        foreach (var (stroke, target) in strokes) if (target >= 0) (drawn[target] ??= new List<int>()).Add(0);
        var pairs = new List<(FormulaDrawing, FormulaDrawing)>();
        for (int i = 0; i < moves.Count; i++)
        {
            if (drawn[i] == null) { pairs.Add(moves[i]); continue; }
            var from = strokes.Where(s => s.Target == i).Select(s => s.Stroke.Bounds).Aggregate((a, b) => a.Union(b));
            pairs.Add((Fit(moves[i].To, Box(moves[i].To), from) with { Opacity = 0 }, moves[i].To));
        }
        foreach (var (stroke, target) in strokes)
        {
            var points = Thin(stroke.Points).Select(p => new TexPoint(p.X, p.Y)).ToArray();
            var b = stroke.Bounds;
            var drawing = new FormulaDrawing(TexDrawKind.Polyline, InkText, TexFont.Roman, 0, new TexRect(b.Left, b.Top, b.Width, b.Height), 0, 0, stroke.Width, points);
            if (target < 0) { pairs.Add((drawing, drawing with { Opacity = 0 })); continue; }
            var group = strokes.Where(s => s.Target == target).Select(s => s.Stroke.Bounds).Aggregate((x, y) => x.Union(y));
            pairs.Add((drawing, Fit(drawing, group, Box(moves[target].To)) with { Opacity = 0 }));
        }
        return new FormulaTransition(after, pairs.ToArray(), DurationMilliseconds);
    }

    private static InkBounds Box(FormulaDrawing drawing)
    {
        if (drawing.Kind is not (TexDrawKind.Polyline or TexDrawKind.CubicCurve) || drawing.Points.Count == 0)
            return new InkBounds(drawing.Bounds.X, drawing.Bounds.Y, drawing.Bounds.Right, drawing.Bounds.Bottom);
        return new InkBounds(drawing.Points.Min(p => p.X), drawing.Points.Min(p => p.Y), drawing.Points.Max(p => p.X), drawing.Points.Max(p => p.Y));
    }

    private static double Distance(InkBounds a, InkBounds b) => Math.Pow(a.CenterX - b.CenterX, 2) + Math.Pow(a.CenterY - b.CenterY, 2);

    // The drawing as it would look if the box it lies in were stretched onto another box.
    private static FormulaDrawing Fit(FormulaDrawing drawing, InkBounds from, InkBounds to)
    {
        double sx = to.Width / Math.Max(.5, from.Width), sy = to.Height / Math.Max(.5, from.Height), size = Math.Clamp(Math.Min(sx, sy), .2, 5);
        double X(double x) => to.Left + (x - from.Left) * sx; double Y(double y) => to.Top + (y - from.Top) * sy;
        return drawing with
        {
            Bounds = new TexRect(X(drawing.Bounds.X), Y(drawing.Bounds.Y), drawing.Bounds.Width * sx, drawing.Bounds.Height * sy),
            OriginX = X(drawing.OriginX), Baseline = Y(drawing.Baseline), FontSize = drawing.FontSize * size, Thickness = drawing.Thickness * size,
            Points = drawing.Points.Select(p => new TexPoint(X(p.X), Y(p.Y))).ToArray()
        };
    }

    // Enough points for the shape; the tween moves every one of them on every frame.
    private static IEnumerable<InkPoint> Thin(IReadOnlyList<InkPoint> points)
    {
        int step = Math.Max(1, points.Count / 40);
        for (int i = 0; i < points.Count; i += step) yield return points[i];
        if ((points.Count - 1) % step != 0) yield return points[^1];
    }
}
