using System;

namespace NaturplayCalculator.Presentation.Input;

/// <summary>Reveals an insertion point or row without resetting the reader's scroll position.</summary>
public static class CaretViewport
{
    public static double Reveal(double offset, double viewport, double extent, double start, double length, double margin)
    {
        double maximum = Math.Max(0, extent - viewport);
        offset = Math.Clamp(offset, 0, maximum);
        if (viewport <= 0) return offset;
        margin = Math.Clamp(margin, 0, viewport / 4);
        if (length > viewport - 2 * margin || start < offset + margin)
            offset = start - margin;
        else if (start + length > offset + viewport - margin)
            offset = start + length - viewport + margin;
        return Math.Clamp(offset, 0, maximum);
    }
}
