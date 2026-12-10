using System.Buffers;
using System.Runtime.CompilerServices;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     From component planes to RGBA: chroma brought up to the luma grid (the triangle filter of the
///     IJG's "fancy upsampling" for the common 2× cases, replication otherwise), then JFIF's YCbCr to RGB in
///     fixed point. Works a row at a time with three pooled rows of scratch. At a reduced decode scale
///     the planes are smaller and the geometry the same.
/// </summary>
internal static class JpegColorConverter
{
    /// <summary>Every row of the frame as RGBA, each converted by <paramref name="toSrgb" />, when there is one, while it is still in cache.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    public static void ToRgba(JpegFrame frame, PixelBuffer output, SrgbMatrixTransform8? toSrgb)
    {
        var converter = new JpegRowConverter(frame);
        try
        {
            if (toSrgb is { } transform)
            {
                for (var row = 0; row < frame.OutputHeight; row++)
                {
                    var rgba = output.Row(row);
                    converter.Convert(row, rgba);
                    transform.Apply(rgba, 4);
                }
            }
            else
            {
                for (var row = 0; row < frame.OutputHeight; row++)
                    converter.Convert(row, output.Row(row));
            }
        }
        finally
        {
            converter.Dispose();
        }
    }

    /// <summary>A four-component frame's inks, C, M, Y and K, in the four bytes of each of <paramref name="output" />'s pixels.</summary>
    public static void ToInks(JpegFrame frame, PixelBuffer output)
    {
        var converter = new JpegRowConverter(frame);
        try
        {
            for (var row = 0; row < frame.OutputHeight; row++)
                converter.ConvertInks(row, output.Row(row));
        }
        finally
        {
            converter.Dispose();
        }
    }

    /// <summary>The same rows as <see cref="ToRgba" />, handed one at a time to <paramref name="sink" /> instead of kept.</summary>
    public static void ToRows(JpegFrame frame, IRowSink sink)
    {
        var converter = new JpegRowConverter(frame);
        var rgba = ArrayPool<byte>.Shared.Rent(frame.OutputWidth * 4);
        try
        {
            var row = rgba.AsSpan(0, frame.OutputWidth * 4);
            for (var y = 0; y < frame.OutputHeight; y++)
            {
                converter.Convert(y, row);
                sink.Accept(row);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rgba);
            converter.Dispose();
        }
    }

    /// <summary>
    ///     The components interleaved, unconverted: luma alone, or Y, Cb and Cr with the chroma upsampled as for RGB, or the four
    ///     samples of a CMYK or YCCK frame the same way.
    /// </summary>
    public static void ToComponents(JpegFrame frame, Span<byte> output)
    {
        var width = frame.OutputWidth;
        var y = frame.Components[0];
        var count = frame.Components.Length;
        if (count == 1)
        {
            for (var row = 0; row < frame.OutputHeight; row++)
                y.Plane.AsSpan(row * y.PlaneStride, width).CopyTo(output.Slice(row * width, width));
            return;
        }

        if (y.HorizontalFactor != frame.MaxHorizontalFactor || y.VerticalFactor != frame.MaxVerticalFactor)
            throw new ImageDecodeException("JPEG luma is subsampled, which is not supported.");

        var pool = ArrayPool<byte>.Shared;
        var rows = new byte[count][];
        var widest = 0;
        for (var i = 1; i < count; i++)
        {
            rows[i] = pool.Rent(width);
            widest = Math.Max(widest, frame.Components[i].ScaledWidth);
        }

        var blend = pool.Rent(widest);
        try
        {
            for (var row = 0; row < frame.OutputHeight; row++)
            {
                for (var i = 1; i < count; i++)
                    UpsampledRow(frame.Components[i], frame, row, rows[i].AsSpan(0, width), blend);
                var luma = y.Plane.AsSpan(row * y.PlaneStride, width);
                var target = output.Slice(row * width * count, width * count);
                for (int x = 0, o = 0; x < width; x++, o += count)
                {
                    target[o] = luma[x];
                    for (var i = 1; i < count; i++)
                        target[o + i] = rows[i][x];
                }
            }
        }
        finally
        {
            for (var i = 1; i < count; i++)
                pool.Return(rows[i]);
            pool.Return(blend);
        }
    }

    internal static void GrayToRgba(ReadOnlySpan<byte> luma, Span<byte> rgba)
    {
        for (int x = 0, o = 0; x < luma.Length; x++, o += 4)
        {
            var v = luma[x];
            rgba[o] = v;
            rgba[o + 1] = v;
            rgba[o + 2] = v;
            rgba[o + 3] = 255;
        }
    }

    /// <summary>One chroma component's samples along output row <paramref name="row" />, at full width.</summary>
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    internal static void UpsampledRow(JpegComponent c, JpegFrame frame, int row, Span<byte> output, byte[] blend)
    {
        var hScale = frame.MaxHorizontalFactor / c.HorizontalFactor;
        var vScale = frame.MaxVerticalFactor / c.VerticalFactor;
        var width = frame.OutputWidth;
        var chromaWidth = c.ScaledWidth;
        var last = chromaWidth - 1;

        if (hScale == 1 && vScale == 1)
        {
            c.Plane.AsSpan(c.RowOffset(row), width).CopyTo(output);
            return;
        }

        // Vertically: the two nearest chroma rows blended 3:1 (2×), or the one row that covers (other).
        ReadOnlySpan<byte> source;
        var lastRow = c.ScaledHeight - 1;
        if (vScale == 2)
        {
            var near = Math.Min(lastRow, row / 2);
            var far = (row & 1) == 0 ? Math.Max(0, near - 1) : Math.Min(lastRow, near + 1);
            var nearRow = c.Plane.AsSpan(c.RowOffset(near), chromaWidth);
            var farRow = c.Plane.AsSpan(c.RowOffset(far), chromaWidth);
            var blended = blend.AsSpan(0, chromaWidth);
            BlendThreeToOne(nearRow, farRow, blended);
            source = blended;
        }
        else
        {
            source = c.Plane.AsSpan(c.RowOffset(Math.Min(lastRow, row / vScale)), chromaWidth);
        }

        if (hScale == 2)
        {
            // Horizontally 2×: each output sample is 3/4 its own chroma sample and 1/4 the neighbour's.
            var fullPairs = width / 2;
            if (fullPairs > 0)
            {
                output[0] = (byte)((3 * source[0] + source[0] + 2) >> 2);
                output[1] = (byte)((3 * source[0] + source[Math.Min(last, 1)] + 1) >> 2);
            }

            var i = JpegColorConverterAvx2.IsSupported ? JpegColorConverterAvx2.UpsampleHorizontal2x(source, output, fullPairs) : 1;
            for (; i < fullPairs; i++)
            {
                var s = source[i];
                var x = i * 2;
                output[x] = (byte)((3 * s + source[i - 1] + 2) >> 2);
                output[x + 1] = (byte)((3 * s + source[Math.Min(last, i + 1)] + 1) >> 2);
            }

            if ((width & 1) == 1)
            {
                var tail = Math.Min(last, fullPairs);
                output[width - 1] = (byte)((3 * source[tail] + source[Math.Max(0, tail - 1)] + 2) >> 2);
            }

            return;
        }

        for (var x = 0; x < width; x++)
            output[x] = source[Math.Min(last, x / hScale)];
    }

    /// <summary>JFIF: R = Y + 1.402 Cr', G = Y − 0.344136 Cb' − 0.714136 Cr', B = Y + 1.772 Cb', with Cb' = Cb − 128.</summary>
    internal static void YCbCrToRgba(ReadOnlySpan<byte> y, ReadOnlySpan<byte> cb, ReadOnlySpan<byte> cr, Span<byte> rgba)
    {
        const int shift = 16;
        const int half = 1 << (shift - 1);
        const int crToR = 91881; // 1.402 * 65536
        const int cbToG = 22554; // 0.344136
        const int crToG = 46802; // 0.714136
        const int cbToB = 116130; // 1.772

        var done = JpegColorConverterAvx2.IsSupported ? JpegColorConverterAvx2.YCbCrToRgba(y, cb, cr, rgba) : 0;
        for (int x = done, o = done * 4; x < y.Length; x++, o += 4)
        {
            var luma = y[x] << shift;
            var cbv = cb[x] - 128;
            var crv = cr[x] - 128;
            rgba[o] = Clamp((luma + crToR * crv + half) >> shift);
            rgba[o + 1] = Clamp((luma - cbToG * cbv - crToG * crv + half) >> shift);
            rgba[o + 2] = Clamp((luma + cbToB * cbv + half) >> shift);
            rgba[o + 3] = 255;
        }
    }

    /// <summary>R, G and B as a frame the markers say is RGB stores them, opaque.</summary>
    internal static void RgbToRgba(ReadOnlySpan<byte> r, ReadOnlySpan<byte> g, ReadOnlySpan<byte> b, Span<byte> rgba)
    {
        for (int x = 0, o = 0; x < r.Length; x++, o += 4)
        {
            rgba[o] = r[x];
            rgba[o + 1] = g[x];
            rgba[o + 2] = b[x];
            rgba[o + 3] = 255;
        }
    }

    /// <summary>
    ///     Adobe CMYK, uncalibrated: each sample is the inverse of its ink (255 none), and a colour is the light its ink and the
    ///     black both leave, R = C × K / 255, rounded as Skia does. No profile is applied here: a CMYK profile in the file is a
    ///     separate concern, as it is for every decoder that reads one without colour management.
    /// </summary>
    internal static void CmykToRgba(ReadOnlySpan<byte> c, ReadOnlySpan<byte> m, ReadOnlySpan<byte> y, ReadOnlySpan<byte> k, Span<byte> rgba)
    {
        for (int x = 0, o = 0; x < c.Length; x++, o += 4)
        {
            var black = k[x];
            rgba[o] = MultiplyDiv255(c[x], black);
            rgba[o + 1] = MultiplyDiv255(m[x], black);
            rgba[o + 2] = MultiplyDiv255(y[x], black);
            rgba[o + 3] = 255;
        }
    }

    /// <summary>
    ///     YCCK: Y, Cb and Cr of the three inks, converted as JFIF's YCbCr and inverted back to Adobe's samples (libjpeg's
    ///     <c>ycck_cmyk_convert</c>), then the CMYK of <see cref="CmykToRgba" />.
    /// </summary>
    internal static void YcckToRgba(ReadOnlySpan<byte> y, ReadOnlySpan<byte> cb, ReadOnlySpan<byte> cr, ReadOnlySpan<byte> k, Span<byte> rgba)
    {
        YCbCrToRgba(y, cb, cr, rgba);
        for (int x = 0, o = 0; x < y.Length; x++, o += 4)
        {
            var black = k[x];
            rgba[o] = MultiplyDiv255((byte)(255 - rgba[o]), black);
            rgba[o + 1] = MultiplyDiv255((byte)(255 - rgba[o + 1]), black);
            rgba[o + 2] = MultiplyDiv255((byte)(255 - rgba[o + 2]), black);
        }
    }

    /// <summary>Adobe CMYK as inks: each sample is the inverse of its ink, so the ink is 255 less it.</summary>
    internal static void CmykToInks(ReadOnlySpan<byte> c, ReadOnlySpan<byte> m, ReadOnlySpan<byte> y, ReadOnlySpan<byte> k, Span<byte> inks)
    {
        for (int x = 0, o = 0; x < c.Length; x++, o += 4)
        {
            inks[o] = (byte)(255 - c[x]);
            inks[o + 1] = (byte)(255 - m[x]);
            inks[o + 2] = (byte)(255 - y[x]);
            inks[o + 3] = (byte)(255 - k[x]);
        }
    }

    /// <summary>
    ///     YCCK as inks: JFIF's YCbCr gives 255 less each Adobe sample of C, M and Y (libjpeg's <c>ycck_cmyk_convert</c>),
    ///     which is the ink itself; K is stored as in CMYK.
    /// </summary>
    internal static void YcckToInks(ReadOnlySpan<byte> y, ReadOnlySpan<byte> cb, ReadOnlySpan<byte> cr, ReadOnlySpan<byte> k, Span<byte> inks)
    {
        YCbCrToRgba(y, cb, cr, inks);
        for (int x = 0, o = 3; x < k.Length; x++, o += 4)
            inks[o] = (byte)(255 - k[x]);
    }

    // a × b / 255, rounded to nearest: Skia's SkMulDiv255Round.
    private static byte MultiplyDiv255(byte a, byte b)
    {
        var product = a * b + 128;
        return (byte)((product + (product >> 8)) >> 8);
    }

    /// <summary>out[i] = (3·near[i] + far[i] + 2) &gt;&gt; 2, a vector of 16-bit lanes at a time.</summary>
    private static void BlendThreeToOne(ReadOnlySpan<byte> near, ReadOnlySpan<byte> far, Span<byte> output)
    {
        var i = 0;
        if (System.Numerics.Vector.IsHardwareAccelerated && near.Length >= System.Numerics.Vector<byte>.Count)
        {
            var nears = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, System.Numerics.Vector<byte>>(near);
            var fars = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, System.Numerics.Vector<byte>>(far);
            var outs = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, System.Numerics.Vector<byte>>(output);
            var three = new System.Numerics.Vector<ushort>(3);
            var two = new System.Numerics.Vector<ushort>(2);
            for (var v = 0; v < nears.Length; v++)
            {
                System.Numerics.Vector.Widen(nears[v], out var nearLow, out var nearHigh);
                System.Numerics.Vector.Widen(fars[v], out var farLow, out var farHigh);
                var low = System.Numerics.Vector.ShiftRightLogical(nearLow * three + farLow + two, 2);
                var high = System.Numerics.Vector.ShiftRightLogical(nearHigh * three + farHigh + two, 2);
                outs[v] = System.Numerics.Vector.Narrow(low, high);
            }

            i = nears.Length * System.Numerics.Vector<byte>.Count;
        }

        for (; i < near.Length; i++)
            output[i] = (byte)((3 * near[i] + far[i] + 2) >> 2);
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
}
