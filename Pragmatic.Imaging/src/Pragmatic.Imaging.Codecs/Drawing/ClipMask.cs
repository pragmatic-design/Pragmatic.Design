using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Where drawing may reach: each pixel holds how much of it a path covers, from 0 to 255, worked out by exact area as a
///     fill is. A shape drawn through the mask shows in each pixel by its own coverage times the mask's, as Skia's
///     anti-aliased clip does. Clips nest by <see cref="Intersect" />: a pixel keeps the product of the two.
/// </summary>
/// <remarks>
///     The mask is the size of the image it clips, in memory the garbage collector does not manage, as a
///     <see cref="PixelBuffer" /> is: dispose it. Where two clip edges cross the same pixel, the product of their coverages
///     stands for the area of the intersection, which it equals only when the edges do not overlap there.
/// </remarks>
public sealed class ClipMask : IDisposable
{
    private readonly PixelBuffer _mask;

    private ClipMask(PixelBuffer mask) => _mask = mask;

    public int Width => _mask.Width;

    public int Height => _mask.Height;

    /// <summary>A mask of <paramref name="width" /> by <paramref name="height" /> pixels, holding what <paramref name="path" /> covers under <paramref name="rule" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a size below one pixel or a rule that is not a fill rule.</exception>
    public static ClipMask FromPath(int width, int height, VectorPath path, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        var mask = new PixelBuffer(width, height, PixelFormat.Gray8);
        try
        {
            mask.Pixels.Clear();
            var bounds = Rasterize(mask, path, rule, new PixelRectangle(0, 0, width, height));
            return new ClipMask(mask) { Bounds = bounds };
        }
        catch
        {
            mask.Dispose();
            throw;
        }
    }

    /// <summary>Narrow the mask to what <paramref name="path" /> also covers: each pixel keeps the product of the two coverages.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rule" /> is not a fill rule.</exception>
    public ClipMask Intersect(VectorPath path, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        if (Bounds.IsEmpty)
            return this;
        // Outside the bounds the mask is 0 and stays 0 whatever the path covers: the path is drawn within them only, and
        // the product taken there.
        using var other = new PixelBuffer(Width, Height, PixelFormat.Gray8);
        other.Pixels.Clear();
        var drawn = Rasterize(other, path, rule, Bounds);
        for (var y = Bounds.Top; y < Bounds.Bottom; y++)
            Narrow(_mask.Row(y)[Bounds.Left..Bounds.Right], other.Row(y)[Bounds.Left..Bounds.Right]);
        Bounds = Bounds.Intersect(drawn);
        return this;
    }

    /// <summary>
    ///     The rectangle outside which every pixel of the mask is 0: a path drawn through the clip is worked out within it
    ///     only. Empty when the mask lets nothing through.
    /// </summary>
    internal PixelRectangle Bounds { get; private set; }

    // Each mask byte times the other's, over 255, rounded: (a × b + 127) / 255. A vector of bytes at a time, where the
    // division is (t + 1 + (t >> 8)) >> 8, equal to t / 255 for every t below 65,535, and t is at most 65,152.
    private static void Narrow(Span<byte> pixels, ReadOnlySpan<byte> narrowing)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var bias = new Vector<ushort>(127);
            var one = new Vector<ushort>(1);
            for (; i + Vector<byte>.Count <= pixels.Length; i += Vector<byte>.Count)
            {
                Vector.Widen(new Vector<byte>(pixels[i..]), out var aLow, out var aHigh);
                Vector.Widen(new Vector<byte>(narrowing[i..]), out var bLow, out var bHigh);
                var low = aLow * bLow + bias;
                var high = aHigh * bHigh + bias;
                low = (low + one + (low >> 8)) >> 8;
                high = (high + one + (high >> 8)) >> 8;
                Vector.Narrow(low, high).CopyTo(pixels[i..]);
            }
        }

        for (; i < pixels.Length; i++)
            pixels[i] = (byte)((pixels[i] * narrowing[i] + 127) / 255);
    }

    public void Dispose() => _mask.Dispose();

    internal ReadOnlySpan<byte> Row(int y) => _mask.Row(y);

    // The path's coverage written into a mask already cleared, within the window; returns the rectangle written to.
    private static PixelRectangle Rasterize(PixelBuffer mask, VectorPath path, FillRule rule, PixelRectangle window)
    {
        if (path.IsEmpty)
            return default;
        using var edges = new EdgeList(mask.Width, mask.Height, window);
        PathFlattener.Flatten(path, ImageDrawing.CurveTolerance, edges);
        var sink = new MaskSink(mask);
        CoverageRasterizer.Fill(edges, rule, ref sink);
        return sink.Written;
    }
}
