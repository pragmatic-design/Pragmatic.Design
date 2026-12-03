using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Vector shapes drawn onto an image, in place and anti-aliased: each pixel takes the part of its area the shape covers,
///     worked out exactly, not sampled.
/// </summary>
public static class ImageDrawing
{
    /// <summary>
    ///     How far, in pixels, the straight lines a curve is drawn with may stray from the curve. A tenth of a pixel changes
    ///     a pixel's coverage by a tenth at most, which an 8-bit image shows as no more than the rounding of an edge.
    /// </summary>
    public const float CurveTolerance = 0.1f;

    /// <summary>
    ///     Fill <paramref name="path" /> with <paramref name="colour" /> in source-over: its alpha, times how much of each
    ///     pixel the path covers under <paramref name="rule" />, says how much of the colour shows there. What falls outside
    ///     the image is dropped; every contour is closed.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rule" /> is not a fill rule.</exception>
    public static void Fill(PixelBuffer image, VectorPath path, Rgba colour, FillRule rule = FillRule.NonZero) =>
        FillWithin(image, path, colour, rule, CurveTolerance);

    /// <summary>
    ///     Stroke <paramref name="path" /> with <paramref name="colour" /> in source-over, as <paramref name="style" /> says:
    ///     the band of its width centred on each contour, with its joins and caps, dashed if it has a pattern. Each pixel
    ///     takes the area of it the band covers, exactly where the band does not overlap itself. A closed contour is joined
    ///     at its start; an open one is capped at both ends, and so is each dash. The width is in pixels, after any
    ///     transform the path was given.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown for a width that is not a number greater than zero, a miter limit below 1, a join or cap that is not one
    ///     of the values, a dash length below zero or not a number, a pattern whose lengths are all zero, or an offset that is
    ///     not a number.
    /// </exception>
    public static void Stroke(PixelBuffer image, VectorPath path, Rgba colour, StrokeStyle style) =>
        StrokeWithin(image, path, colour, style, CurveTolerance);

    // A finer tolerance, for a test that needs the curve itself as the reference.
    internal static void FillWithin(PixelBuffer image, VectorPath path, Rgba colour, FillRule rule, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(path);
        // A range check, not Enum.IsDefined: that reads a cache the runtime holds weakly, rebuilt on the calling thread after
        // any collection.
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        if (colour.A == 0 || path.IsEmpty)
            return;

        using var edges = new EdgeList(image.Width, image.Height);
        PathFlattener.Flatten(path, tolerance, edges);
        Paint(image, edges, colour, rule);
    }

    internal static void StrokeWithin(PixelBuffer image, VectorPath path, Rgba colour, StrokeStyle style, float tolerance)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        var pattern = Pattern(style);
        if (colour.A == 0 || path.IsEmpty)
            return;

        // A dash is measured along the lines that stand for a curve, which are shorter than it: along a long curve the error
        // adds up and moves the dashes. Ten times finer lines keep it to the tolerance at the far end of the ellipse in the
        // tests.
        var lines = new PolylineSet();
        PathFlattener.Polylines(path, pattern.Length > 0 ? tolerance / 10 : tolerance, lines);
        if (pattern.Length > 0)
            lines = Dasher.Dash(lines, pattern, style.DashOffset);
        using var edges = new EdgeList(image.Width, image.Height);
        Stroker.Stroke(lines, style, tolerance, edges);
        Paint(image, edges, colour, FillRule.NonZero);
    }

    // The style checked, and its dashes as an even number of lengths.
    private static float[] Pattern(StrokeStyle style)
    {
        if (!(style.Width > 0) || !float.IsFinite(style.Width))
            throw new ArgumentOutOfRangeException(nameof(style), style.Width, "A stroke's width is a number greater than zero.");
        if (!(style.MiterLimit >= 1) || !float.IsFinite(style.MiterLimit))
            throw new ArgumentOutOfRangeException(nameof(style), style.MiterLimit, "A miter limit is a number of at least 1.");
        if ((uint)style.Join > (uint)LineJoin.Bevel)
            throw new ArgumentOutOfRangeException(nameof(style), style.Join, "Not a line join.");
        if ((uint)style.Cap > (uint)LineCap.Square)
            throw new ArgumentOutOfRangeException(nameof(style), style.Cap, "Not a line cap.");
        if (!float.IsFinite(style.DashOffset))
            throw new ArgumentOutOfRangeException(nameof(style), style.DashOffset, "A dash offset is a finite number.");

        var dashes = style.Dashes;
        if (dashes is null || dashes.Count == 0)
            return [];
        var total = 0f;
        foreach (var length in dashes)
        {
            if (!(length >= 0) || !float.IsFinite(length))
                throw new ArgumentOutOfRangeException(nameof(style), length, "A dash length is a finite number of zero or more.");
            total += length;
        }

        if (!(total > 0))
            throw new ArgumentOutOfRangeException(nameof(style), total, "A dash pattern needs a length greater than zero.");

        var pattern = new float[dashes.Count % 2 == 0 ? dashes.Count : dashes.Count * 2];
        for (var i = 0; i < pattern.Length; i++)
            pattern[i] = dashes[i % dashes.Count];
        return pattern;
    }

    private static void Paint(PixelBuffer image, EdgeList edges, Rgba colour, FillRule rule)
    {
        var row = ArrayPool<float>.Shared.Rent(image.Width * 4);
        try
        {
            var sink = new SolidColourSink(image, colour, row);
            CoverageRasterizer.Fill(edges, rule, ref sink);
        }
        finally
        {
            ArrayPool<float>.Shared.Return(row);
        }
    }
}
