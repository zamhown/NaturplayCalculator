#nullable enable
using System;
using Naturplay.Handwriting;

namespace NaturplayCalculator.Presentation.Handwriting;

/// <summary>How the paper is seen: a point of it lies at <c>point * Scale + (X, Y)</c> of the sheet.</summary>
public readonly record struct SheetView(double Scale, double X, double Y);

/// <summary>The rules by which the sheet for handwriting is laid out. It has two parts: the
/// paper, which is written on and can be moved and enlarged, and a strip under it for what
/// does not belong to the writing, the value of the formula and its other readings. The
/// strip is as tall as what it holds, so nothing lies over the paper and nothing is cut
/// off; and the view of the paper follows the formula only as far as it must.</summary>
public static class SheetLayout
{
    /// <summary>What a formula keeps clear of the edges of the paper that shows.</summary>
    public const double Margin = 12;
    /// <summary>The furthest the paper is seen from, and the closest.</summary>
    public const double SmallestView = .4, LargestView = 4;
    /// <summary>The smallest a result is set against its usual size before it is scrolled instead.</summary>
    public const double SmallestResult = .6;
    /// <summary>The space between a result and the other readings beside it.</summary>
    public const double Gap = 24;

    /// <summary>The view after the formula changed, or the paper that shows changed its
    /// size. The view moves by as much as the formula is cut off, and no more. A formula
    /// too large to show is seen from further away, unless the writer enlarged the view:
    /// that is theirs, and then only a caret that is typed at is kept in sight.</summary>
    /// <param name="width">The size of the paper that shows, in units of the sheet.</param>
    /// <param name="box">The formula, in units of the paper.</param>
    /// <param name="caretX">Where the caret stands, when typing put it there.</param>
    /// <param name="top">The height of what lies over the top of the paper, the title bar of the
    /// window: the paper shows through it, but a formula there could not be pressed.</param>
    public static SheetView Reveal(SheetView view, double width, double height, InkBounds box, double? caretX = null, double top = 0)
    {
        double roomX = width - 2 * Margin, roomY = height - top - 2 * Margin;
        if (roomX <= 0 || roomY <= 0 || box.Width <= 0 || box.Height <= 0) return view;
        double scale = view.Scale;
        bool fits = box.Width * scale <= roomX + 1e-9 && box.Height * scale <= roomY + 1e-9;
        if (!fits && scale <= 1)
        {
            scale = Math.Max(SmallestView, Math.Min(scale, Math.Min(roomX / box.Width, roomY / box.Height)));
            fits = box.Width * scale <= roomX + 1e-9 && box.Height * scale <= roomY + 1e-9;
        }
        // Seen from further away, the formula keeps its upper left corner where it was.
        double x = view.X + box.Left * (view.Scale - scale), y = view.Y + box.Top * (view.Scale - scale);
        if (fits || view.Scale <= 1)
        {
            x += Shift(box.Left * scale + x, box.Right * scale + x, 0, width);
            y += Shift(box.Top * scale + y, box.Bottom * scale + y, top, height);
        }
        if (!fits && caretX is { } caret) x += Shift(caret * scale + x, caret * scale + x, 0, width);
        return new SheetView(scale, x, y);
    }

    // By how much a stretch from one place to another must move to lie inside the margins
    // of the room between two edges; when it is longer than the room, its beginning shows.
    private static double Shift(double from, double to, double start, double end)
    {
        if (from < start + Margin || to - from > end - start - 2 * Margin) return start + Margin - from;
        return to > end - Margin ? end - Margin - to : 0;
    }

    /// <summary>How much smaller a result of some height is set to fit the height its strip may have.</summary>
    public static double ResultScale(double height, double limit) =>
        height <= limit || height <= 0 ? 1 : Math.Max(SmallestResult, limit / height);

    /// <summary>Whether the other readings stand on the line of the result, at its end,
    /// instead of on a line of their own over it.</summary>
    public static bool Beside(double result, double choices, double available) =>
        result <= 0 || result + Gap + choices <= available;
}
