#nullable enable
using System;
using Naturplay.Handwriting;

namespace NaturplayCalculator.Presentation.Handwriting;

/// <summary>How the paper is seen: a point of it lies at <c>point * Scale + (X, Y)</c> of the sheet.</summary>
public readonly record struct SheetView(double Scale, double X, double Y);

/// <summary>The rules by which the sheet of the calculator is laid out. It has two parts: the
/// paper, which holds the formula, is written on and can be moved and enlarged, and a strip
/// under it for what does not belong to the writing: the value of the formula, the steps of
/// its calculation, its result and its other readings. The strip is as tall as what it
/// holds, so nothing lies over the paper and nothing is cut off; and the view of the paper
/// follows the formula only as far as it must.</summary>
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
    /// <param name="caret">Where the caret stands, when typing put it there.</param>
    /// <param name="top">The height of what lies over the top of the paper, the title bar of the
    /// window: the paper shows through it, but a formula there could not be pressed.</param>
    /// <param name="smallest">The furthest the view is taken for the formula: see <see cref="Readable"/>.
    /// A view the writer took further away than that is left as it is.</param>
    /// <param name="enlarge">Whether the view was taken further away for the formula and not by
    /// the writer: it then comes back as far as the formula allows.</param>
    public static SheetView Reveal(SheetView view, double width, double height, InkBounds box, InkBounds? caret = null, double top = 0,
        double smallest = SmallestView, bool enlarge = false)
    {
        double roomX = width - 2 * Margin, roomY = height - top - 2 * Margin;
        if (roomX <= 0 || roomY <= 0 || box.Width <= 0 || box.Height <= 0) return view;
        double scale = enlarge && view.Scale < 1 ? 1 : view.Scale;
        bool fits = box.Width * scale <= roomX + 1e-9 && box.Height * scale <= roomY + 1e-9;
        if (!fits && scale <= 1)
        {
            scale = Math.Max(Math.Min(smallest, view.Scale), Math.Min(scale, Math.Min(roomX / box.Width, roomY / box.Height)));
            fits = box.Width * scale <= roomX + 1e-9 && box.Height * scale <= roomY + 1e-9;
        }
        // Seen from further away, the formula keeps its upper left corner where it was.
        double x = view.X + box.Left * (view.Scale - scale), y = view.Y + box.Top * (view.Scale - scale);
        if (fits || view.Scale <= 1)
        {
            x += Shift(box.Left * scale + x, box.Right * scale + x, 0, width);
            y += Shift(box.Top * scale + y, box.Bottom * scale + y, top, height);
        }
        if (!fits && caret is { } at)
        {
            x += Shift(at.Left * scale + x, at.Right * scale + x, 0, width);
            y += Shift(at.Top * scale + y, at.Bottom * scale + y, top, height);
        }
        return new SheetView(scale, x, y);
    }

    // By how much a stretch from one place to another must move to lie inside the margins
    // of the room between two edges. One too long for the margins but not for the room is
    // centred, and shows whole; of one longer than the room, the beginning shows.
    private static double Shift(double from, double to, double start, double end)
    {
        double length = to - from, room = end - start;
        if (length > room - 2 * Margin && length <= room) return (start + end - from - to) / 2;
        if (from < start + Margin || length > room) return start + Margin - from;
        return to > end - Margin ? end - Margin - to : 0;
    }

    /// <summary>The furthest a view is taken for a formula set in some type: its type is not
    /// shown smaller than can be read. A longer formula is followed by its caret instead.</summary>
    public static double Readable(double type, double smallestType) => Math.Clamp(smallestType / type, SmallestView, 1);

    /// <summary>The most the strip may take of a sheet. While the formula is written it is
    /// less than half: the paper is what the sheet is for. Once the result was asked for,
    /// the steps and the result may have all that the formula leaves.</summary>
    /// <param name="formula">The height of the formula as it shows, or as it would show from as far as it can be read.</param>
    public static double StripLimit(double sheet, double top, double formula, bool solved) =>
        Math.Max(sheet * .45, solved ? sheet - top - formula - 2 * Margin : 0);

    /// <summary>The height in which the steps are scrolled when they have no room: what the
    /// result leaves of the strip, and no less than a line, so that they are never left out.</summary>
    public static double StepsRoom(double limit, double result, double line) => Math.Max(line, limit - result);

    /// <summary>The view after the paper was moved by a distance on the sheet.</summary>
    public static SheetView Scroll(SheetView view, double across, double down) => view with { X = view.X + across, Y = view.Y + down };

    /// <summary>The view after the paper was enlarged by a factor: the place under the pointer stays where it is.</summary>
    public static SheetView Zoom(SheetView view, double x, double y, double factor)
    {
        double scale = Math.Clamp(view.Scale * factor, SmallestView, LargestView);
        return new SheetView(scale, x - (x - view.X) * scale / view.Scale, y - (y - view.Y) * scale / view.Scale);
    }

    /// <summary>The view after one step of a pinch, which enlarges by its magnification.</summary>
    public static SheetView Pinch(SheetView view, double x, double y, double magnification) => Zoom(view, x, y, 1 + magnification);

    /// <summary>How much smaller a result of some height is set to fit the height its strip
    /// may have, together with the steps over it: it gives them room before they are scrolled.</summary>
    public static double ResultScale(double height, double limit, double steps = 0) =>
        height + steps <= limit || height <= 0 ? 1 : Math.Max(SmallestResult, (limit - steps) / height);

    /// <summary>Whether the other readings stand on the line of the result, at its end,
    /// instead of on a line of their own over it.</summary>
    public static bool Beside(double result, double choices, double available) =>
        result <= 0 || result + Gap + choices <= available;
}

/// <summary>What a pointer that is pressed on the paper does.</summary>
public enum SheetAction { Write, Select, Pan }

/// <summary>What the pointer means on the paper. The hand writes: the left button, a finger
/// or a pen draws a stroke. With the shift key it selects in the formula instead, and so it
/// does where no handwriting can be read. The other buttons of the mouse drag the paper.</summary>
public static class SheetPointer
{
    /// <summary>How far a pointer may travel on the screen and still have tapped.</summary>
    public const double TapReach = 3;

    public static SheetAction Begin(bool mouse, bool left, bool shift, bool canRead) =>
        mouse && !left ? SheetAction.Pan : shift || !canRead ? SheetAction.Select : SheetAction.Write;

    /// <summary>Whether a pointer that travelled so far tapped: a tap puts the caret into the
    /// formula, or opens its menu, where a longer way writes, selects or drags.</summary>
    public static bool IsTap(double travelled) => travelled < TapReach;
}
