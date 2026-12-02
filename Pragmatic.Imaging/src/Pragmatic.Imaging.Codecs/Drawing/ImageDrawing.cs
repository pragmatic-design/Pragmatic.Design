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
