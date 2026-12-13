using System;

namespace Naturplay.Handwriting;

/// <summary>Draws what is to be read into the picture the model takes: trimmed to its ink,
/// scaled to fit a square from the top left with its proportions kept, and normalized as
/// the model was trained. The rest of the square is padding. No platform graphics are used,
/// so the same strokes give the same picture everywhere.</summary>
public static class InkRaster
{
    /// <summary>The side of the square, in pixels.</summary>
    public const int Size = 448;
    internal const float Mean = 0.9545467f, Deviation = 0.15394445f;
    // A dot, or one short stroke, is not blown up to fill the square: the pen is never
    // drawn wider than this many pixels.
    internal static double WidestPen = 28;

    public static float[] Render(InkPicture picture)
    {
        if (picture == null) throw new ArgumentNullException(nameof(picture));
        if (picture.IsEmpty) throw new ArgumentException("There is nothing to read.", nameof(picture));
        var bounds = picture.Bounds;
        double scale = Math.Min(Size / bounds.Width, Size / bounds.Height), widest = 0;
        foreach (var stroke in picture.Strokes) widest = Math.Max(widest, stroke.Width);
        if (widest > 0) scale = Math.Min(scale, WidestPen / widest);
        int width = Math.Clamp((int)Math.Ceiling(bounds.Width * scale - 1e-6), 1, Size), height = Math.Clamp((int)Math.Ceiling(bounds.Height * scale - 1e-6), 1, Size);
        var darkness = new float[Size * Size];
        foreach (var (mask, place) in picture.Masks)
            Stamp(darkness, mask, (place.Left - bounds.Left) * scale, (place.Top - bounds.Top) * scale, (place.Right - bounds.Left) * scale, (place.Bottom - bounds.Top) * scale);
        foreach (var stroke in picture.Strokes)
        {
            double radius = Math.Max(.6, stroke.Width * scale / 2);
            var points = stroke.Points;
            for (int i = 0; i < points.Count; i++)
            {
                var from = points[Math.Max(0, i - 1)]; var to = points[i];
                if (i == 0 && points.Count > 1) continue;
                Segment(darkness, (from.X - bounds.Left) * scale, (from.Y - bounds.Top) * scale, (to.X - bounds.Left) * scale, (to.Y - bounds.Top) * scale, radius);
            }
        }
        var image = new float[Size * Size];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                image[y * Size + x] = (1 - darkness[y * Size + x] - Mean) / Deviation;
        return image;
    }

    /// <summary>The picture of an image of ink on paper, as a scan or a rendering gives it.</summary>
    public static float[] Render(GrayImage source)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        int w = source.Width, h = source.Height; var gray = source.Pixels;
        // The paper is what most corners show; everything else is ink.
        Span<byte> corners = stackalloc byte[] { gray[0], gray[w - 1], gray[(h - 1) * w], gray[h * w - 1] };
        byte paper = corners[0]; int votes = 0;
        foreach (byte candidate in corners)
        {
            int count = 0;
            foreach (byte other in corners) if (other == candidate) count++;
            if (count > votes) { votes = count; paper = candidate; }
        }
        int left = w, top = h, right = -1, bottom = -1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (Math.Abs(gray[y * w + x] - paper) > 15)
                { if (x < left) left = x; if (x > right) right = x; if (y < top) top = y; if (y > bottom) bottom = y; }
        if (right < left) { left = top = 0; right = w - 1; bottom = h - 1; }
        int cw = right - left + 1, ch = bottom - top + 1;
        double scale = Math.Min((double)Size / cw, (double)Size / ch);
        int width = Math.Clamp((int)Math.Round(cw * scale), 1, Size), height = Math.Clamp((int)Math.Round(ch * scale), 1, Size);
        var image = new float[Size * Size];
        double stepX = (double)cw / width, stepY = (double)ch / height;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double value = Sample(gray, w, left, top, cw, ch, (x + .5) * stepX, (y + .5) * stepY, stepX, stepY);
                image[y * Size + x] = ((float)(value / 255) - Mean) / Deviation;
            }
        return image;
    }

    // The average of the source over the footprint of one target pixel, or, where the
    // source is being enlarged, the value between its four nearest pixels.
    private static double Sample(byte[] source, int stride, int left, int top, int width, int height, double u, double v, double spanX, double spanY)
    {
        if (spanX <= 1 && spanY <= 1)
        {
            double fx = Math.Clamp(u - .5, 0, width - 1), fy = Math.Clamp(v - .5, 0, height - 1);
            int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(width - 1, x0 + 1), y1 = Math.Min(height - 1, y0 + 1);
            double tx = fx - x0, ty = fy - y0;
            double upper = source[(top + y0) * stride + left + x0] * (1 - tx) + source[(top + y0) * stride + left + x1] * tx;
            double lower = source[(top + y1) * stride + left + x0] * (1 - tx) + source[(top + y1) * stride + left + x1] * tx;
            return upper * (1 - ty) + lower * ty;
        }
        double fromX = Math.Max(0, u - Math.Max(1, spanX) / 2), toX = Math.Min(width, u + Math.Max(1, spanX) / 2);
        double fromY = Math.Max(0, v - Math.Max(1, spanY) / 2), toY = Math.Min(height, v + Math.Max(1, spanY) / 2);
        double sum = 0, weight = 0;
        for (int y = (int)fromY; y < toY; y++)
        {
            double wy = Math.Min(toY, y + 1) - Math.Max(fromY, y);
            for (int x = (int)fromX; x < toX; x++)
            {
                double wx = Math.Min(toX, x + 1) - Math.Max(fromX, x);
                sum += source[(top + y) * stride + left + x] * wx * wy; weight += wx * wy;
            }
        }
        return weight > 0 ? sum / weight : 255;
    }

    private static void Stamp(float[] darkness, InkMask mask, double left, double top, double right, double bottom)
    {
        double spanX = mask.Width / (right - left), spanY = mask.Height / (bottom - top);
        int fromX = Math.Max(0, (int)Math.Floor(left)), toX = Math.Min(Size - 1, (int)Math.Ceiling(right) - 1);
        int fromY = Math.Max(0, (int)Math.Floor(top)), toY = Math.Min(Size - 1, (int)Math.Ceiling(bottom) - 1);
        for (int y = fromY; y <= toY; y++)
            for (int x = fromX; x <= toX; x++)
            {
                double u = (x + .5 - left) * spanX, v = (y + .5 - top) * spanY;
                if (u < 0 || v < 0 || u > mask.Width || v > mask.Height) continue;
                float value = (float)(Sample(mask.Coverage, mask.Width, 0, 0, mask.Width, mask.Height, u, v, spanX, spanY) / 255);
                if (value > darkness[y * Size + x]) darkness[y * Size + x] = value;
            }
    }

    // A round pen dragged from one point to the next.
    private static void Segment(float[] darkness, double x0, double y0, double x1, double y1, double radius)
    {
        int fromX = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1) - radius - 1)), toX = Math.Min(Size - 1, (int)Math.Ceiling(Math.Max(x0, x1) + radius + 1));
        int fromY = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1) - radius - 1)), toY = Math.Min(Size - 1, (int)Math.Ceiling(Math.Max(y0, y1) + radius + 1));
        double dx = x1 - x0, dy = y1 - y0, length = dx * dx + dy * dy;
        for (int y = fromY; y <= toY; y++)
            for (int x = fromX; x <= toX; x++)
            {
                double px = x + .5 - x0, py = y + .5 - y0;
                double t = length > 0 ? Math.Clamp((px * dx + py * dy) / length, 0, 1) : 0;
                double ex = px - t * dx, ey = py - t * dy;
                float value = (float)Math.Clamp(radius + .5 - Math.Sqrt(ex * ex + ey * ey), 0, 1);
                if (value > darkness[y * Size + x]) darkness[y * Size + x] = value;
            }
    }
}
