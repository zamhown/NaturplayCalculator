#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Naturplay.Handwriting;
using Naturplay.Tex;

namespace NaturplayCalculator.Presentation.Handwriting;

/// <summary>The glyphs of the formula fonts as coverage bitmaps (see make-glyph-atlas.ps1).
/// A handwritten addition is read together with the formula already on the page; the
/// formula is drawn for the model from here, without the graphics of any platform.</summary>
public sealed class GlyphAtlas
{
    /// <param name="Left">From the pen position to the left edge of the bitmap, in atlas pixels.</param>
    /// <param name="Top">From the baseline to the top edge of the bitmap; negative above it.</param>
    public readonly record struct Glyph(InkMask Mask, double Advance, double Left, double Top);

    private readonly Dictionary<(char Character, bool Italic), Glyph> glyphs = new();
    private static readonly Lazy<GlyphAtlas> shared = new(() =>
    {
        using var resource = typeof(GlyphAtlas).Assembly.GetManifestResourceStream("glyph-atlas")
            ?? throw new InvalidOperationException("The glyph atlas is not part of this assembly.");
        return new GlyphAtlas(resource);
    });

    public static GlyphAtlas Default => shared.Value;
    /// <summary>The pixels of one em in the atlas.</summary>
    public double Em { get; }

    public GlyphAtlas(Stream compressed)
    {
        using var reader = new BinaryReader(new GZipStream(compressed, CompressionMode.Decompress));
        if (reader.ReadInt32() != 0x3141474E) throw new InvalidDataException("Not a glyph atlas.");
        Em = reader.ReadInt32();
        for (int count = reader.ReadInt32(); count > 0; count--)
        {
            char character = (char)reader.ReadUInt16(); bool italic = reader.ReadByte() != 0;
            double advance = reader.ReadSingle(); int left = reader.ReadInt16(), top = reader.ReadInt16(), width = reader.ReadUInt16(), height = reader.ReadUInt16();
            glyphs[(character, italic)] = new Glyph(new InkMask(reader.ReadBytes(width * height), width, height), advance, left, top);
        }
    }

    /// <summary>The glyph of a character, upright where the font has no italic one.</summary>
    public bool TryGet(char character, bool italic, out Glyph glyph) =>
        glyphs.TryGetValue((character, italic), out glyph) || glyphs.TryGetValue((character, false), out glyph);
}

/// <summary>Draws a typeset formula into the picture the model reads.</summary>
public static class TypesetInk
{
    /// <summary>Adds the formula as the page shows it: its glyphs at their places, its rules
    /// and curves as strokes, and an outlined square in every empty place, which is how an
    /// empty place is shown to the model.</summary>
    /// <param name="scale">Page units for one unit of the layout.</param>
    /// <param name="keep">Which drawings and empty places to add; all when null.</param>
    public static void Add(InkPicture picture, TexRenderResult layout, double originX, double originY, double scale = 1,
        Func<TexDrawCommand, bool>? keep = null, Func<TexHitRegion, bool>? keepSlot = null, GlyphAtlas? atlas = null)
    {
        atlas ??= GlyphAtlas.Default;
        foreach (var command in layout.Commands)
        {
            if (keep != null && !keep(command)) continue;
            if (command.Kind == TexDrawKind.Glyph)
            {
                double pen = command.OriginX, size = command.FontSize / atlas.Em;
                foreach (char character in command.Text)
                {
                    if (!atlas.TryGet(character, command.Font == TexFont.MathItalic, out var glyph)) { pen += command.FontSize * .5; continue; }
                    double left = originX + (pen + glyph.Left * size) * scale, top = originY + (command.Baseline + glyph.Top * size) * scale;
                    picture.Add(glyph.Mask, new InkBounds(left, top, left + glyph.Mask.Width * size * scale, top + glyph.Mask.Height * size * scale));
                    pen += glyph.Advance * size;
                }
            }
            else if (command.Kind == TexDrawKind.Rule)
            {
                var b = command.Bounds;
                bool wide = b.Width >= b.Height;
                double x0 = originX + (wide ? b.X : b.X + b.Width / 2) * scale, y0 = originY + (wide ? b.Y + b.Height / 2 : b.Y) * scale;
                double x1 = originX + (wide ? b.Right : b.X + b.Width / 2) * scale, y1 = originY + (wide ? b.Y + b.Height / 2 : b.Bottom) * scale;
                picture.Add(new InkStroke(new[] { new InkPoint(x0, y0), new InkPoint(x1, y1) }, Math.Max(.5, Math.Min(b.Width, b.Height) * scale)));
            }
            else if (command.Points.Count > 1)
            {
                var points = command.Kind == TexDrawKind.CubicCurve ? Flatten(command.Points) : command.Points;
                picture.Add(new InkStroke(points.Select(p => new InkPoint(originX + p.X * scale, originY + p.Y * scale)).ToArray(), Math.Max(.5, command.Thickness * scale)));
            }
        }
        foreach (var slot in layout.Regions.Where(r => r.IsEmptySlot))
        {
            if (keepSlot != null && !keepSlot(slot)) continue;
            foreach (var stroke in Square(new InkBounds(originX + slot.Bounds.X * scale, originY + slot.Bounds.Y * scale,
                originX + slot.Bounds.Right * scale, originY + slot.Bounds.Bottom * scale))) picture.Add(stroke);
        }
    }

    /// <summary>An outlined square in <paramref name="place"/>, as tall as it and at least as wide as that.</summary>
    public static IEnumerable<InkStroke> Square(InkBounds place)
    {
        double side = Math.Max(place.Height * .86, 1), half = Math.Max(side, Math.Min(place.Width, side * 1.2)) / 2;
        double left = place.CenterX - half * .82, right = place.CenterX + half * .82, top = place.CenterY - side / 2, bottom = place.CenterY + side / 2;
        yield return new InkStroke(new[] { new InkPoint(left, top), new InkPoint(right, top), new InkPoint(right, bottom), new InkPoint(left, bottom), new InkPoint(left, top) },
            Math.Max(.6, side * .055));
    }

    // Cubic segments that share their end points: P0 C1 C2 P3 [C4 C5 P6 ...].
    private static IReadOnlyList<TexPoint> Flatten(IReadOnlyList<TexPoint> control)
    {
        var points = new List<TexPoint> { control[0] };
        for (int i = 0; i + 3 < control.Count; i += 3)
            for (int step = 1; step <= 12; step++)
            {
                double t = step / 12.0, u = 1 - t;
                points.Add(new TexPoint(
                    u * u * u * control[i].X + 3 * u * u * t * control[i + 1].X + 3 * u * t * t * control[i + 2].X + t * t * t * control[i + 3].X,
                    u * u * u * control[i].Y + 3 * u * u * t * control[i + 1].Y + 3 * u * t * t * control[i + 2].Y + t * t * t * control[i + 3].Y));
            }
        return points;
    }
}
