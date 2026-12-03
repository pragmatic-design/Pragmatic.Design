using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>A glyph's outline covered by exact area, as a fill covers a path, into a mask just large enough to hold it.</summary>
internal static unsafe class GlyphRasterizer
{
    /// <summary>
    ///     The coverage of <paramref name="outline" />, in font units and y up, scaled by <paramref name="scale" /> with its
    ///     origin at (<paramref name="dx" />, <paramref name="dy" />) of the mask's frame.
    /// </summary>
    public static GlyphMask Rasterize(VectorPath outline, float scale, float dx, float dy)
    {
        var points = outline.Points;
        if (points.IsEmpty)
            return GlyphMask.Empty;

        // A curve lies within its control points, so their box holds the glyph.
        var (minX, minY, maxX, maxY) = (float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
        foreach (var point in points)
        {
            var x = point.X * scale + dx;
            var y = -point.Y * scale + dy;
            (minX, maxX) = (MathF.Min(minX, x), MathF.Max(maxX, x));
            (minY, maxY) = (MathF.Min(minY, y), MathF.Max(maxY, y));
        }

        var left = (int)MathF.Floor(minX);
        var top = (int)MathF.Floor(minY);
        var width = (int)MathF.Ceiling(maxX) - left;
        var height = (int)MathF.Ceiling(maxY) - top;
        if (width <= 0 || height <= 0)
            return GlyphMask.Empty;

        var path = new VectorPath();
        path.Append(outline, new Matrix3x2(scale, 0, 0, -scale, dx - left, dy - top));
        var mask = new byte[width * height];
        using var edges = EdgeList.Rent(width, height);
        PathFlattener.Flatten(path, ImageDrawing.CurveTolerance, edges);
        fixed (byte* pixels = mask)
        {
            var sink = new MaskSink(pixels, width);
            CoverageRasterizer.Fill(edges, FillRule.NonZero, ref sink);
        }

        return new GlyphMask(left, top, width, height, mask);
    }
}
