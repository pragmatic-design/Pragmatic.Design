using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Pdf.Rendering.Shadings;

/// <summary>
///     Fills a triangle of a mesh into a layer, its colour mixed between its vertices' by where each pixel's centre lies
///     (ISO 32000-1 §8.7.4.5.5: Gouraud shading). A pixel is the triangle's when its centre is inside or on an edge, so two
///     triangles sharing an edge leave no gap between them; a later triangle paints over an earlier one.
/// </summary>
internal static class GouraudTriangles
{
    /// <param name="layer">8-bit RGBA whose pixel (0, 0) is the device's (<paramref name="left" />, <paramref name="top" />).</param>
    /// <param name="left">The device column of the layer's first pixel.</param>
    /// <param name="top">The device row of the layer's first pixel.</param>
    /// <param name="a">A vertex, in device pixels.</param>
    /// <param name="b">A vertex, in device pixels.</param>
    /// <param name="c">A vertex, in device pixels.</param>
    public static void Fill(PixelBuffer layer, int left, int top, MeshVertex a, MeshVertex b, MeshVertex c)
    {
        var area = Edge(a.Point.X, a.Point.Y, b.Point.X, b.Point.Y, c.Point.X, c.Point.Y);
        if (!(MathF.Abs(area) > 1e-6f))
            return;
        var minX = Math.Max((int)MathF.Floor(MathF.Min(a.Point.X, MathF.Min(b.Point.X, c.Point.X)) - left), 0);
        var maxX = Math.Min((int)MathF.Ceiling(MathF.Max(a.Point.X, MathF.Max(b.Point.X, c.Point.X)) - left), layer.Width - 1);
        var minY = Math.Max((int)MathF.Floor(MathF.Min(a.Point.Y, MathF.Min(b.Point.Y, c.Point.Y)) - top), 0);
        var maxY = Math.Min((int)MathF.Ceiling(MathF.Max(a.Point.Y, MathF.Max(b.Point.Y, c.Point.Y)) - top), layer.Height - 1);
        // A little slack on each edge, so a centre on a shared edge is in both triangles whatever the rounding.
        const float slack = -1e-5f;
        for (var y = minY; y <= maxY; y++)
        {
            var py = top + y + 0.5f;
            var row = layer.Row(y);
            for (var x = minX; x <= maxX; x++)
            {
                var px = left + x + 0.5f;
                var wa = Edge(b.Point.X, b.Point.Y, c.Point.X, c.Point.Y, px, py) / area;
                var wb = Edge(c.Point.X, c.Point.Y, a.Point.X, a.Point.Y, px, py) / area;
                var wc = 1f - wa - wb;
                if (wa < slack || wb < slack || wc < slack)
                    continue;
                var colour = a.Colour * wa + b.Colour * wb + c.Colour * wc;
                var o = x * 4;
                row[o] = Channel(colour.X);
                row[o + 1] = Channel(colour.Y);
                row[o + 2] = Channel(colour.Z);
                row[o + 3] = 255;
            }
        }
    }

    // Twice the signed area of the triangle (x0, y0), (x1, y1), (x, y).
    private static float Edge(float x0, float y0, float x1, float y1, float x, float y) => (x1 - x0) * (y - y0) - (y1 - y0) * (x - x0);

    private static byte Channel(float value) => (byte)Math.Clamp((int)(value + 0.5f), 0, 255);
}
