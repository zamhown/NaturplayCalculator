using System;
using System.Collections.Generic;

namespace Naturplay.Handwriting;

/// <summary>A point of a stroke, in the units of the surface it was drawn on.</summary>
public readonly record struct InkPoint(double X, double Y);

/// <summary>A rectangle on the drawing surface.</summary>
public readonly record struct InkBounds(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
    public double CenterX => (Left + Right) / 2;
    public double CenterY => (Top + Bottom) / 2;
    public InkBounds Union(InkBounds other) => new(Math.Min(Left, other.Left), Math.Min(Top, other.Top),
        Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    public bool Intersects(InkBounds other) => other.Left < Right && other.Right > Left && other.Top < Bottom && other.Bottom > Top;
    public bool Contains(double x, double y) => x >= Left && x <= Right && y >= Top && y <= Bottom;
    public InkBounds Inflate(double by) => new(Left - by, Top - by, Right + by, Bottom + by);
}

/// <summary>One stroke of the pen: the points it passed through, and how wide it draws.</summary>
public sealed class InkStroke
{
    public InkStroke(IReadOnlyList<InkPoint> points, double width)
    {
        if (points == null) throw new ArgumentNullException(nameof(points));
        if (points.Count == 0) throw new ArgumentException("A stroke has at least one point.", nameof(points));
        if (!(width > 0) || double.IsInfinity(width)) throw new ArgumentOutOfRangeException(nameof(width));
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue, length = 0;
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y))
                throw new ArgumentException("A stroke has finite points.", nameof(points));
            left = Math.Min(left, p.X); right = Math.Max(right, p.X); top = Math.Min(top, p.Y); bottom = Math.Max(bottom, p.Y);
            if (i > 0) length += Math.Sqrt((p.X - points[i - 1].X) * (p.X - points[i - 1].X) + (p.Y - points[i - 1].Y) * (p.Y - points[i - 1].Y));
        }
        Points = points; Width = width; Length = length;
        Bounds = new InkBounds(left - width / 2, top - width / 2, right + width / 2, bottom + width / 2);
    }

    public IReadOnlyList<InkPoint> Points { get; }
    public double Width { get; }
    /// <summary>The length of the path of the pen.</summary>
    public double Length { get; }
    /// <summary>Everything the stroke covers, the width of the pen included.</summary>
    public InkBounds Bounds { get; }

    /// <summary>The same stroke on a surface scaled by <paramref name="scale"/> and then moved.</summary>
    public InkStroke Transform(double scale, double moveX, double moveY)
    {
        var points = new InkPoint[Points.Count];
        for (int i = 0; i < points.Length; i++) points[i] = new InkPoint(Points[i].X * scale + moveX, Points[i].Y * scale + moveY);
        return new InkStroke(points, Width * scale);
    }
}

/// <summary>A printed symbol as a coverage bitmap, row by row: 0 is paper, 255 is ink.</summary>
public sealed class InkMask
{
    public InkMask(byte[] coverage, int width, int height)
    {
        if (coverage == null) throw new ArgumentNullException(nameof(coverage));
        if (width <= 0 || height <= 0 || coverage.Length != width * height) throw new ArgumentException("The coverage has one byte for every pixel.", nameof(coverage));
        Coverage = coverage; Width = width; Height = height;
    }
    public byte[] Coverage { get; }
    public int Width { get; }
    public int Height { get; }
}

/// <summary>A gray image of ink on paper, row by row: 0 is black, 255 is white.</summary>
public sealed class GrayImage
{
    public GrayImage(byte[] pixels, int width, int height)
    {
        if (pixels == null) throw new ArgumentNullException(nameof(pixels));
        if (width <= 0 || height <= 0 || pixels.Length != width * height) throw new ArgumentException("The image has one byte for every pixel.", nameof(pixels));
        Pixels = pixels; Width = width; Height = height;
    }
    public byte[] Pixels { get; }
    public int Width { get; }
    public int Height { get; }
}

/// <summary>What is to be read: strokes of the pen, and printed symbols that are already
/// on the page, all in the units of one surface.</summary>
public sealed class InkPicture
{
    private readonly List<InkStroke> strokes = new();
    private readonly List<(InkMask Mask, InkBounds Place)> masks = new();

    public IReadOnlyList<InkStroke> Strokes => strokes;
    public IReadOnlyList<(InkMask Mask, InkBounds Place)> Masks => masks;
    public bool IsEmpty => strokes.Count == 0 && masks.Count == 0;

    public void Add(InkStroke stroke) => strokes.Add(stroke ?? throw new ArgumentNullException(nameof(stroke)));

    /// <summary>Adds a printed symbol, stretched over <paramref name="place"/>.</summary>
    public void Add(InkMask mask, InkBounds place)
    {
        if (mask == null) throw new ArgumentNullException(nameof(mask));
        if (!(place.Width > 0) || !(place.Height > 0)) throw new ArgumentException("A printed symbol covers an area.", nameof(place));
        masks.Add((mask, place));
    }

    /// <summary>Everything that is drawn. Undefined for an empty picture.</summary>
    public InkBounds Bounds
    {
        get
        {
            InkBounds? all = null;
            foreach (var stroke in strokes) all = all?.Union(stroke.Bounds) ?? stroke.Bounds;
            foreach (var (_, place) in masks) all = all?.Union(place) ?? place;
            return all ?? default;
        }
    }
}
