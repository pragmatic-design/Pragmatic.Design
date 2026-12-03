using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Where drawing may reach: each pixel holds how much of it a path covers, from 0 to 255, worked out by exact area as a
///     fill is. A shape drawn through the mask shows in each pixel by its own coverage times the mask's, as Skia's
///     anti-aliased clip does. Clips nest by <see cref="Intersect" />: a pixel keeps the product of the two.
/// </summary>
/// <remarks>
///     The mask is the size of the image it clips, in memory the garbage collector does not manage, as a
///     <see cref="PixelBuffer" />'s pixels are, and from the same pool: dispose it. Where two clip edges cross the same pixel,
///     the product of their coverages stands for the area of the intersection, which it equals only when the edges do not
///     overlap there.
/// </remarks>
public sealed unsafe class ClipMask : IDisposable
{
    private byte* _mask;

    private ClipMask(int width, int height, byte* mask)
    {
        Width = width;
        Height = height;
        _mask = mask;
    }

    public int Width { get; }

    public int Height { get; }

    private nuint Length => (nuint)Width * (nuint)Height;

    /// <summary>A mask of <paramref name="width" /> by <paramref name="height" /> pixels, holding what <paramref name="path" /> covers under <paramref name="rule" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown for a size below one pixel or a rule that is not a fill rule.</exception>
    public static ClipMask FromPath(int width, int height, VectorPath path, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var length = (long)width * height;
        if (length > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(width), $"A mask of {width}x{height} needs {length} bytes, more than one span can address.");

        var mask = NativeBufferPool.Rent((nuint)length);
        try
        {
            new Span<byte>(mask, (int)length).Clear();
            var bounds = Rasterize(mask, width, height, path, rule, new PixelRectangle(0, 0, width, height));
            return new ClipMask(width, height, mask) { Bounds = bounds };
        }
        catch
        {
            NativeBufferPool.Return(mask, (nuint)length);
            throw;
        }
    }

    /// <summary>
    ///     Draw the mask again, in the memory it already holds, as what <paramref name="path" /> covers under
    ///     <paramref name="rule" />: the clip <see cref="FromPath" /> would make at this size, without making one. A scene
    ///     drawn again and again keeps one mask and resets it, as a canvas keeps its clip.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rule" /> is not a fill rule.</exception>
    public ClipMask Reset(VectorPath path, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        ThrowIfDisposed();
        // Outside the bounds the mask is already 0: only the rows of the rectangle the last path wrote need clearing.
        var span = Bounds.Right - Bounds.Left;
        for (var y = Bounds.Top; y < Bounds.Bottom; y++)
            new Span<byte>(_mask + (long)y * Width + Bounds.Left, span).Clear();
        Bounds = Rasterize(_mask, Width, Height, path, rule, new PixelRectangle(0, 0, Width, Height));
        return this;
    }

    /// <summary>Narrow the mask to what <paramref name="path" /> also covers: each pixel keeps the product of the two coverages.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="rule" /> is not a fill rule.</exception>
    public ClipMask Intersect(VectorPath path, FillRule rule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(path);
        if ((uint)rule > (uint)FillRule.EvenOdd)
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Not a fill rule.");
        ThrowIfDisposed();
        if (Bounds.IsEmpty)
            return this;
        // Outside the bounds the mask is 0 and stays 0 whatever the path covers: the path is drawn within them only, and
        // the product taken there.
        var other = NativeBufferPool.Rent(Length);
        try
        {
            new Span<byte>(other, (int)Length).Clear();
            var drawn = Rasterize(other, Width, Height, path, rule, Bounds);
            var span = Bounds.Right - Bounds.Left;
            for (var y = Bounds.Top; y < Bounds.Bottom; y++)
            {
                var at = (long)y * Width + Bounds.Left;
                Narrow(new Span<byte>(_mask + at, span), new ReadOnlySpan<byte>(other + at, span));
            }

            Bounds = Bounds.Intersect(drawn);
        }
        finally
        {
            NativeBufferPool.Return(other, Length);
        }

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

    public void Dispose()
    {
        Release();
        GC.SuppressFinalize(this);
    }

    ~ClipMask() => Release();

    internal ReadOnlySpan<byte> Row(int y)
    {
        ThrowIfDisposed();
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return new ReadOnlySpan<byte>(_mask + (long)y * Width, Width);
    }

    private void Release()
    {
        if (_mask is null)
            return;
        NativeBufferPool.Return(_mask, Length);
        _mask = null;
    }

    private void ThrowIfDisposed()
    {
        if (_mask is null)
            throw new ObjectDisposedException(nameof(ClipMask));
    }

    // The path's coverage written into a mask already cleared, within the window; returns the rectangle written to.
    private static PixelRectangle Rasterize(byte* mask, int width, int height, VectorPath path, FillRule rule, PixelRectangle window)
    {
        if (path.IsEmpty)
            return default;
        using var edges = EdgeList.Rent(width, height, window);
        PathFlattener.Flatten(path, ImageDrawing.CurveTolerance, edges);
        var sink = new MaskSink(mask, width);
        CoverageRasterizer.Fill(edges, rule, ref sink);
        return sink.Written;
    }
}
