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
            Rasterize(mask, path, rule);
            return new ClipMask(mask);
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
        using var other = new PixelBuffer(Width, Height, PixelFormat.Gray8);
        Rasterize(other, path, rule);
        var pixels = _mask.Pixels;
        var narrowing = other.Pixels;
        for (var i = 0; i < pixels.Length; i++)
            pixels[i] = (byte)((pixels[i] * narrowing[i] + 127) / 255);
        return this;
    }

    public void Dispose() => _mask.Dispose();

    internal ReadOnlySpan<byte> Row(int y) => _mask.Row(y);

    private static void Rasterize(PixelBuffer mask, VectorPath path, FillRule rule)
    {
        mask.Pixels.Clear();
        if (path.IsEmpty)
            return;
        using var edges = new EdgeList(mask.Width, mask.Height);
        PathFlattener.Flatten(path, ImageDrawing.CurveTolerance, edges);
        var sink = new MaskSink(mask);
        CoverageRasterizer.Fill(edges, rule, ref sink);
    }
}
