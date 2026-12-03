using System.Buffers;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Vector shapes drawn onto an image, in place and anti-aliased: each pixel takes the part of its area the shape covers,
///     worked out exactly, not sampled.
/// </summary>
public static partial class ImageDrawing
{
    /// <summary>
    ///     How far, in pixels, the straight lines a curve is drawn with may stray from the curve. A tenth of a pixel changes
    ///     a pixel's coverage by a tenth at most, which an 8-bit image shows as no more than the rounding of an edge.
    /// </summary>
    public const float CurveTolerance = 0.1f;

    /// <summary>
    ///     Fill <paramref name="path" /> with <paramref name="paint" />: in each pixel the paint's alpha, times how much of the
    ///     pixel the path covers under <paramref name="rule" />, times <paramref name="opacity" />, says how much of the
    ///     <paramref name="mode" /> blend of the paint with the image shows. What falls outside the image is dropped; every
    ///     contour is closed. An <see cref="Rgba" /> is a solid paint. Through <paramref name="clip" />, each pixel shows by
    ///     the mask's coverage too.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown when <paramref name="rule" /> is not a fill rule, <paramref name="mode" /> not a blend mode,
    ///     <paramref name="opacity" /> outside 0..1, or a value of <paramref name="paint" /> out of its range.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clip" /> is not the size of <paramref name="image" />.</exception>
    public static void Fill(PixelBuffer image, VectorPath path, Paint paint, FillRule rule = FillRule.NonZero, BlendMode mode = BlendMode.Normal,
        float opacity = 1f, ClipMask? clip = null) =>
        FillWithin(image, path, paint, rule, CurveTolerance, mode, opacity, clip);

    /// <summary>
    ///     Stroke <paramref name="path" /> with <paramref name="paint" />, as <paramref name="style" /> says: the band of its
    ///     width centred on each contour, with its joins and caps, dashed if it has a pattern, painted as
    ///     <see cref="Fill" /> paints. Each pixel takes the area of it the band covers, exactly where the band does not
    ///     overlap itself. A closed contour is joined at its start; an open one is capped at both ends, and so is each dash.
    ///     The width is in pixels, after any transform the path was given.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     Thrown for a width that is not a number greater than zero, a miter limit below 1, a join or cap that is not one
    ///     of the values, a dash length below zero or not a number, a pattern whose lengths are all zero, an offset that is
    ///     not a number; or as <see cref="Fill" /> for the mode, the opacity and the paint.
    /// </exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="clip" /> is not the size of <paramref name="image" />.</exception>
    public static void Stroke(PixelBuffer image, VectorPath path, Paint paint, StrokeStyle style, BlendMode mode = BlendMode.Normal,
        float opacity = 1f, ClipMask? clip = null) =>
        StrokeWithin(image, path, paint, style, CurveTolerance, mode, opacity, clip);

    // A finer tolerance, for a test that needs the curve itself as the reference.
    internal static void FillWithin(PixelBuffer image, VectorPath path, Paint paint, FillRule rule, float tolerance,
        BlendMode mode = BlendMode.Normal, float opacity = 1f, ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(path);
        // A range check, not Enum.IsDefined: that reads a cache the runtime holds weakly, rebuilt on the calling thread after
        // any collection.
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        if (!Paintable(image, paint, mode, opacity, clip) || path.IsEmpty)
            return;

        using var edges = Edges(image, clip);
        PathFlattener.Flatten(path, tolerance, edges);
        PaintEdges(image, edges, paint, rule, mode, opacity, clip);
    }

    internal static void StrokeWithin(PixelBuffer image, VectorPath path, Paint paint, StrokeStyle style, float tolerance,
        BlendMode mode = BlendMode.Normal, float opacity = 1f, ClipMask? clip = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        var scratch = StrokeScratch.Rent();
        try
        {
            var pattern = Pattern(style, scratch);
            if (!Paintable(image, paint, mode, opacity, clip) || path.IsEmpty)
                return;

            // A dash is measured along the lines that stand for a curve, which are shorter than it: along a long curve the
            // error adds up and moves the dashes. Ten times finer lines keep it to the tolerance at the far end of the
            // ellipse in the tests. Each dash then keeps only the points that hold it within the rest of the tolerance of
            // those lines.
            var lines = scratch.Lines;
            PathFlattener.Polylines(path, pattern.Length > 0 ? tolerance / 10 : tolerance, lines);
            if (pattern.Length > 0)
                lines = Dasher.Dash(lines, pattern, style.DashOffset, tolerance - tolerance / 10, scratch);
            using var edges = Edges(image, clip);
            Stroker.Stroke(lines, style, tolerance, edges, scratch);
            PaintEdges(image, edges, paint, FillRule.NonZero, mode, opacity, clip);
        }
        finally
        {
            scratch.Return();
        }
    }

    // The lines of a path cut to the image, or to the part of it the clip lets through: what lies outside would show by 0.
    private static EdgeList Edges(PixelBuffer image, ClipMask? clip) =>
        clip is null ? EdgeList.Rent(image.Width, image.Height) : EdgeList.Rent(image.Width, image.Height, clip.Bounds);

    // The paint, mode, opacity and clip checked; false when nothing would show.
    private static bool Paintable(PixelBuffer image, Paint paint, BlendMode mode, float opacity, ClipMask? clip)
    {
        ArgumentNullException.ThrowIfNull(paint);
        if (clip is not null && (clip.Width != image.Width || clip.Height != image.Height))
            throw new ArgumentException($"The clip is {clip.Width}x{clip.Height}, the image {image.Width}x{image.Height}.", nameof(clip));
        if ((uint)mode > (uint)BlendMode.Lighten)
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Not a blend mode.");
        if (!(opacity >= 0f && opacity <= 1f))
            throw new ArgumentOutOfRangeException(nameof(opacity), opacity, "Opacity runs from 0 to 1.");
        paint.Validate();
        return opacity > 0f && paint is not SolidPaint { Colour.A: 0 } && clip is not { Bounds.IsEmpty: true };
    }

    // The style checked, and its dashes as an even number of lengths, written into the scratch's room for them.
    private static ReadOnlySpan<float> Pattern(StrokeStyle style, StrokeScratch scratch)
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
        // By index: a foreach over the interface would box the list's enumerator.
        for (var i = 0; i < dashes.Count; i++)
        {
            var length = dashes[i];
            if (!(length >= 0) || !float.IsFinite(length))
                throw new ArgumentOutOfRangeException(nameof(style), length, "A dash length is a finite number of zero or more.");
            total += length;
        }

        if (!(total > 0))
            throw new ArgumentOutOfRangeException(nameof(style), total, "A dash pattern needs a length greater than zero.");

        var pattern = scratch.Pattern(dashes.Count % 2 == 0 ? dashes.Count : dashes.Count * 2);
        for (var i = 0; i < pattern.Length; i++)
            pattern[i] = dashes[i % dashes.Count];
        return pattern;
    }

    private static void PaintEdges(PixelBuffer image, EdgeList edges, Paint paint, FillRule rule, BlendMode mode, float opacity, ClipMask? clip)
    {
        var below = ArrayPool<float>.Shared.Rent(image.Width * 4);
        var above = ArrayPool<float>.Shared.Rent(image.Width * 4);
        var sink = new PaintSink(image, paint, mode, opacity, clip, below, above);
        try
        {
            CoverageRasterizer.Fill(edges, rule, ref sink);
        }
        finally
        {
            sink.Release();
            ArrayPool<float>.Shared.Return(below);
            ArrayPool<float>.Shared.Return(above);
        }
    }
}
