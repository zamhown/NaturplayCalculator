#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Presentation.Layout;

namespace NaturplayCalculator.Presentation.Animation;

/// <summary>An sRGB color with straight alpha, as each host's system palette supplies it.</summary>
public readonly record struct PaintColor(byte A, byte R, byte G, byte B)
{
    public PaintColor WithOpacity(double opacity) => this with { A = (byte)Math.Clamp(Math.Round(A * opacity), 0, 255) };
}

public enum PaintKind
{
    /// <summary>The union of <see cref="PaintCommand.Rects"/>, filled once so a translucent color does not darken where they meet.</summary>
    Region,
    /// <summary>An empty operand slot with rounded corners.</summary>
    RoundedRect,
    Rect,
    /// <summary>The glyph run of <see cref="PaintCommand.Drawing"/> on its baseline.</summary>
    Glyph,
    /// <summary>The open polyline or cubic curve of <see cref="PaintCommand.Drawing"/>, with square caps.</summary>
    Stroke,
    /// <summary>The insertion caret, a vertical line.</summary>
    Line
}

/// <summary>One drawing instruction in the formula's canvas units, after the host's
/// canvas offset. Every host draws the same list, so ink, scope, placeholders and
/// selection follow one set of rules on every platform.</summary>
public sealed record PaintCommand(PaintKind Kind, PaintColor Color)
{
    public IReadOnlyList<TexRect> Rects { get; init; } = Array.Empty<TexRect>();
    public double Radius { get; init; }
    public FormulaDrawing? Drawing { get; init; }
    public TexPoint From { get; init; }
    public TexPoint To { get; init; }
    public double Thickness { get; init; }
    /// <summary>A stroke of the pen: its ends and corners are round.</summary>
    public bool Round { get; init; }
}

/// <summary>The colors of one formula view.</summary>
public readonly record struct FormulaPalette(PaintColor Ink, PaintColor Insertion, PaintColor Slot, PaintColor Inactive, PaintColor Selection);

/// <summary>Device pixels per canvas unit, and where the canvas origin falls in device pixels.</summary>
public readonly record struct DeviceGrid(double Scale, double X, double Y);

public static class FormulaPaint
{
    public const double SelectionInflateX = 1.5, SelectionInflateY = 2, SlotRadius = 2, CaretThickness = 1.6;

    /// <param name="offsetX">Where the host's drawing origin sits inside its canvas.</param>
    /// <param name="offsetY">Where the host's drawing origin sits inside its canvas.</param>
    /// <param name="grid">Present when placeholder frames and rules should land on whole device pixels.</param>
    public static IReadOnlyList<PaintCommand> Build(FormulaFrame frame, FormulaPalette palette, IReadOnlyList<TexRect> selection,
        TexSpan? activeScope, TexCaretStop? caret, DeviceGrid? grid, double offsetX, double offsetY)
    {
        var commands = new List<PaintCommand>();
        // Merge overlapping boxes into one region so translucent system selection
        // color does not become darker where glyphs and structural rules meet.
        if (selection.Count > 0)
            commands.Add(new PaintCommand(PaintKind.Region, palette.Selection)
            {
                Rects = selection.Select(r => new TexRect(r.X - SelectionInflateX, r.Y - SelectionInflateY,
                    r.Width + 2 * SelectionInflateX, r.Height + 2 * SelectionInflateY)).ToArray()
            });
        foreach (var drawing in frame.Drawing)
        {
            if (drawing.Opacity <= .001) continue;
            bool active = activeScope is not { } scope || drawing.Span.Start >= scope.Start && drawing.Span.End <= scope.End;
            bool placeholder = IsPlaceholder(drawing);
            var ink = (drawing.IsSlot || placeholder ? palette.Slot : active ? palette.Ink : palette.Inactive).WithOpacity(drawing.Opacity);
            // An empty slot and an operand placeholder are the same solid, translucent block.
            if (drawing.IsSlot || placeholder)
                commands.Add(new PaintCommand(PaintKind.RoundedRect, ink) { Rects = new[] { Block(drawing, placeholder, grid, offsetX, offsetY) }, Radius = SlotRadius });
            else if (drawing.Kind == TexDrawKind.Glyph) commands.Add(new PaintCommand(PaintKind.Glyph, ink) { Drawing = drawing });
            else if (drawing.Kind == TexDrawKind.Rule)
                commands.Add(new PaintCommand(PaintKind.Rect, ink) { Rects = new[] { grid is { } g ? AlignedBar(drawing.Bounds, g, offsetX, offsetY) : drawing.Bounds } });
            else if (drawing.Points.Count >= 2)
                commands.Add(new PaintCommand(PaintKind.Stroke, ink) { Drawing = drawing, Thickness = drawing.Thickness, Round = drawing.Text == Handwriting.InkMorph.InkText });
        }
        if (caret != null)
            commands.Add(new PaintCommand(PaintKind.Line, palette.Insertion)
            {
                From = new TexPoint(caret.X, caret.Top), To = new TexPoint(caret.X, caret.Top + caret.Height), Thickness = CaretThickness
            });
        return commands;
    }

    /// <summary>An operand placeholder (the layout's square), drawn as a solid block rather than a glyph.</summary>
    public static bool IsPlaceholder(FormulaDrawing drawing) => drawing.Kind == TexDrawKind.Polyline && drawing.Text == "□" && drawing.Points.Count > 0;

    // The block fills the cell of a digit: the placeholder's outline including its
    // stroke, or the slot's own bounds. With a grid its edges land on whole device pixels.
    private static TexRect Block(FormulaDrawing drawing, bool placeholder, DeviceGrid? grid, double offsetX, double offsetY)
    {
        var cell = drawing.Bounds;
        if (placeholder)
        {
            double half = drawing.Thickness / 2, left = drawing.Points.Min(p => p.X) - half, top = drawing.Points.Min(p => p.Y) - half;
            cell = new TexRect(left, top, drawing.Points.Max(p => p.X) + half - left, drawing.Points.Max(p => p.Y) + half - top);
        }
        return grid is { } g ? AlignedBar(cell, g, offsetX, offsetY) : cell;
    }

    private static TexRect AlignedBar(TexRect bounds, DeviceGrid grid, double offsetX, double offsetY)
    {
        var bar = PixelFrame.Bar(bounds.X + offsetX, bounds.Y + offsetY, bounds.Right + offsetX, bounds.Bottom + offsetY, grid.Scale, grid.X, grid.Y);
        return new TexRect(bar.Left - offsetX, bar.Top - offsetY, bar.Right - bar.Left, bar.Bottom - bar.Top);
    }
}

/// <summary>The visible extent of a laid-out formula, used to fit a static key face to its strokes.</summary>
public static class FormulaInk
{
    /// <summary>Text a key face draws in the interface font, like the labels around it:
    /// letters, digits and the few signs every interface font carries. Other symbols
    /// keep the math font.</summary>
    public static bool IsLabelText(string text) => text.Length > 0
        && text.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '−' or '-' or '+' or '!' or '%' or '.' or ',');

    /// <summary>A single run of text on one baseline, such as an operator name.
    /// An outlined operand placeholder stands on the baseline like a character.</summary>
    public static bool IsWord(TexRenderResult layout) => layout.Commands.Count > 0 && !layout.Regions.Any(region => region.IsEmptySlot)
        && layout.Commands.All(command => (command.Kind == TexDrawKind.Glyph || command.Text == "□")
            && Math.Abs(command.Baseline - layout.Commands[0].Baseline) < .01 && Math.Abs(command.FontSize - layout.Commands[0].FontSize) < .01);

    public static (double Left, double Top, double Right, double Bottom) Box(TexRenderResult layout)
    {
        var ink = layout.Commands.Select(command =>
        {
            if (command.Points.Count == 0) return command.Bounds;
            double left = command.Points.Min(p => p.X) - command.Thickness / 2;
            double top = command.Points.Min(p => p.Y) - command.Thickness / 2;
            return new TexRect(left, top,
                command.Points.Max(p => p.X) + command.Thickness / 2 - left,
                command.Points.Max(p => p.Y) + command.Thickness / 2 - top);
        }).ToArray();
        double inkTop = ink.Min(r => r.Y), inkBottom = ink.Max(r => r.Bottom);
        if (IsWord(layout))
        {
            // A word spans one typographic band, from above the ascenders to below
            // the descenders, rather than its own strokes: cos and log then keep
            // the baseline of sin and ln wherever their faces are centred.
            var first = layout.Commands[0];
            inkTop = Math.Min(inkTop, first.Baseline - .85 * first.FontSize);
            inkBottom = Math.Max(inkBottom, first.Baseline + .35 * first.FontSize);
        }
        return (ink.Min(r => r.X), inkTop, ink.Max(r => r.Right), inkBottom);
    }
}
