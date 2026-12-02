using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;

namespace Pragmatic.Imaging.Codecs.Transforms;

/// <summary>
///     Halves an image, the step that takes a large image most of the way to a small one at a fraction of a kernel's cost. A side of even
///     length is halved in pairs, the rounded mean of a 2×2 block on an image of even sides: the vertical sum is a widening add of two rows,
///     the horizontal one pairs adjacent pixels with AVX2 unpacks where the hardware has them. A side of odd length is halved by a tent,
///     [1, 2, 1] / 4 centred on its even pixels, the edge pixel standing in for the one past it: pairs would start at one edge and leave the
///     other's pixel alone, so a mirror of the image would be halved from different pairs (#1086). The tent is symmetric, gives the same
///     count of pixels, <c>(n + 1) / 2</c>, and spans half a pixel past each edge (<see cref="AxisGeometry.Halved" />). That path is for
///     opaque 8-bit RGBA; a translucent image, or another format, takes the same weights in floats, premultiplied when translucent so a
///     transparent pixel does not darken its neighbour.
/// </summary>
internal static class BoxReduce
{
    /// <param name="source">The image to halve.</param>
    /// <param name="translucent">Whether any pixel of the source is translucent: the caller checks once for every halving.</param>
    public static PixelBuffer Half(PixelBuffer source, bool translucent)
    {
        if (source.Format != PixelFormat.Rgba8 || translucent)
            return HalfInFloats(source, translucent);
        var width = (source.Width + 1) / 2;
        var height = (source.Height + 1) / 2;
        var tent = source.Height % 2 != 0;
        var destination = new PixelBuffer(width, height);
        var sums = ArrayPool<ushort>.Shared.Rent(source.Width * 4);
        try
        {
            var rowSums = sums.AsSpan(0, source.Width * 4);
            for (var y = 0; y < height; y++)
            {
                if (tent)
                    SumTent(source.Row(Math.Max(y * 2 - 1, 0)), source.Row(y * 2), source.Row(Math.Min(y * 2 + 1, source.Height - 1)), rowSums);
                else
                    SumRows(source.Row(y * 2), source.Row(y * 2 + 1), rowSums);
                Reduce(rowSums, source.Width, tent, destination.Row(y));
            }

            return destination;
        }
        catch
        {
            destination.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(sums);
        }
    }

    // The same weights on the rows widened to floats, rounded half up as the integer path rounds.
    private static PixelBuffer HalfInFloats(PixelBuffer source, bool premultiply)
    {
        var scale = PixelRows.Scale(source.Format);
        var width = (source.Width + 1) / 2;
        var height = (source.Height + 1) / 2;
        var tent = source.Height % 2 != 0;
        var rowFloats = source.Width * 4;
        var destination = new PixelBuffer(width, height, source.Format);
        var pool = ArrayPool<float>.Shared;
        var above = pool.Rent(rowFloats);
        var centre = pool.Rent(rowFloats);
        var below = pool.Rent(rowFloats);
        var column = pool.Rent(rowFloats);
        var means = pool.Rent(width * 4);
        try
        {
            for (var y = 0; y < height; y++)
            {
                Widen(source, y * 2, centre, premultiply, scale);
                Widen(source, Math.Min(y * 2 + 1, source.Height - 1), below, premultiply, scale);
                if (!tent && source.Width % 2 == 0)
                {
                    // Both sides even: the 2×2 mean, summed in the order it always was, so its bytes stay those of every earlier release.
                    for (var x = 0; x < width; x++)
                    {
                        var x0 = x * 2 * 4;
                        var x1 = x0 + 4;
                        for (var c = 0; c < 4; c++)
                            means[x * 4 + c] = (centre[x0 + c] + centre[x1 + c] + below[x0 + c] + below[x1 + c]) * 0.25f;
                    }
                }
                else
                {
                    if (tent)
                    {
                        Widen(source, Math.Max(y * 2 - 1, 0), above, premultiply, scale);
                        for (var i = 0; i < rowFloats; i++)
                            column[i] = (above[i] + 2 * centre[i] + below[i]) * 0.25f;
                    }
                    else
                    {
                        for (var i = 0; i < rowFloats; i++)
                            column[i] = (centre[i] + below[i]) * 0.5f;
                    }

                    for (var x = 0; x < width; x++)
                    {
                        var (left, middle, right, weight) = Taps(x, source.Width);
                        for (var c = 0; c < 4; c++)
                        {
                            means[x * 4 + c] = weight == 4
                                ? (column[left * 4 + c] + 2 * column[middle * 4 + c] + column[right * 4 + c]) * 0.25f
                                : (column[middle * 4 + c] + column[right * 4 + c]) * 0.5f;
                        }
                    }
                }

                if (premultiply)
                    PixelRows.Unpremultiply(means.AsSpan(0, width * 4), scale);
                PixelRows.Narrow(source.Format, means.AsSpan(0, width * 4), destination.Row(y));
            }

            return destination;
        }
        catch
        {
            destination.Dispose();
            throw;
        }
        finally
        {
            pool.Return(above);
            pool.Return(centre);
            pool.Return(below);
            pool.Return(column);
            pool.Return(means);
        }
    }

    private static void Widen(PixelBuffer source, int row, float[] into, bool premultiply, float scale)
    {
        PixelRows.Widen(source.Format, source.Row(row), into);
        if (premultiply)
            PixelRows.Premultiply(into.AsSpan(0, source.Width * 4), scale);
    }

    /// <summary>
    ///     The pixels output pixel <paramref name="x" /> reads on an axis of <paramref name="length" />, and the weight they sum to: a pair
    ///     (<c>middle</c>, <c>right</c>) of weight 2 on an even length, a tent (<c>left</c>, 2 × <c>middle</c>, <c>right</c>) of weight 4
    ///     on an odd one, its edge pixels standing in for the ones past them.
    /// </summary>
    private static (int Left, int Middle, int Right, int Weight) Taps(int x, int length) =>
        length % 2 == 0 ? (x * 2, x * 2, x * 2 + 1, 2) : (Math.Max(x * 2 - 1, 0), x * 2, Math.Min(x * 2 + 1, length - 1), 4);

    /// <summary>sums[i] = a[i] + 2 b[i] + c[i], widened: the vertical tent of an odd height.</summary>
    internal static void SumTent(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, ReadOnlySpan<byte> c, Span<ushort> sums)
    {
        for (var i = 0; i < sums.Length; i++)
            sums[i] = (ushort)(a[i] + 2 * b[i] + c[i]);
    }

    /// <summary>
    ///     One output row from the vertical sums of a source row: the pairs of <see cref="PairPixels" /> where both sides are even, and
    ///     otherwise the pairs or the tent each axis takes, divided by the weight of both and rounded half up.
    /// </summary>
    /// <param name="sums">The vertical sums: of two rows, or of the tent's three when <paramref name="verticalTent" />.</param>
    /// <param name="sourceWidth">The width of the source row.</param>
    /// <param name="verticalTent">Whether the sums are the tent's, of weight 4, rather than a pair's, of weight 2.</param>
    /// <param name="output">The output row.</param>
    internal static void Reduce(ReadOnlySpan<ushort> sums, int sourceWidth, bool verticalTent, Span<byte> output)
    {
        if (!verticalTent && sourceWidth % 2 == 0)
        {
            PairPixels(sums, sourceWidth, output);
            return;
        }

        var verticalShift = verticalTent ? 2 : 1;
        for (var x = 0; x < output.Length / 4; x++)
        {
            var (left, middle, right, weight) = Taps(x, sourceWidth);
            var shift = verticalShift + (weight == 4 ? 2 : 1);
            var half = 1 << (shift - 1);
            for (var c = 0; c < 4; c++)
            {
                var sum = weight == 4
                    ? sums[left * 4 + c] + 2 * sums[middle * 4 + c] + sums[right * 4 + c]
                    : sums[middle * 4 + c] + sums[right * 4 + c];
                output[x * 4 + c] = (byte)((sum + half) >> shift);
            }
        }
    }

    /// <summary>sums[i] = a[i] + b[i], widened.</summary>
    internal static void SumRows(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, Span<ushort> sums)
    {
        var i = 0;
        if (Vector.IsHardwareAccelerated && a.Length >= Vector<byte>.Count)
        {
            var va = MemoryMarshal.Cast<byte, Vector<byte>>(a);
            var vb = MemoryMarshal.Cast<byte, Vector<byte>>(b);
            var vs = MemoryMarshal.Cast<ushort, Vector<ushort>>(sums);
            var o = 0;
            for (var v = 0; v < va.Length; v++)
            {
                Vector.Widen(va[v], out var aLow, out var aHigh);
                Vector.Widen(vb[v], out var bLow, out var bHigh);
                vs[o++] = aLow + bLow;
                vs[o++] = aHigh + bHigh;
            }

            i = va.Length * Vector<byte>.Count;
        }

        for (; i < a.Length; i++)
            sums[i] = (ushort)(a[i] + b[i]);
    }

    /// <summary>out pixel j = (sums of pixel 2j + sums of pixel 2j+1 + 2) &gt;&gt; 2, per channel.</summary>
    internal static void PairPixels(ReadOnlySpan<ushort> sums, int sourceWidth, Span<byte> output)
    {
        var outputPixels = output.Length / 4;
        var fullPairs = sourceWidth / 2;
        var j = 0;

        if (Avx2.IsSupported && fullPairs >= 4)
        {
            unsafe
            {
                fixed (ushort* s = sums)
                fixed (byte* o = output)
                {
                    var two = Vector256.Create((ushort)2);
                    // Eight source pixels (32 ushorts) make four output pixels (16 bytes) per step.
                    for (; j + 4 <= fullPairs; j += 4)
                    {
                        var a = Avx.LoadVector256(s + j * 8); // pixels 2j .. 2j+3
                        var b = Avx.LoadVector256(s + j * 8 + 16); // pixels 2j+4 .. 2j+7
                        var evens = Avx2.UnpackLow(a.AsUInt64(), b.AsUInt64()); // A0 B0 A2 B2
                        var odds = Avx2.UnpackHigh(a.AsUInt64(), b.AsUInt64()); // A1 B1 A3 B3
                        var pairs = Avx2.Add(evens.AsUInt16(), odds.AsUInt16()); // A0+A1 B0+B1 A2+A3 B2+B3
                        var ordered = Avx2.Permute4x64(pairs.AsUInt64(), 0xD8).AsUInt16(); // A01 A23 B01 B23
                        var mean = Avx2.ShiftRightLogical(Avx2.Add(ordered, two), 2);
                        var packed = Avx2.PackUnsignedSaturate(mean.AsInt16(), Vector256<short>.Zero); // lane0: 8 bytes, lane1: 8 bytes
                        var bytes = Avx2.Permute4x64(packed.AsUInt64(), 0x08).GetLower().AsByte(); // the two 8-byte halves together
                        bytes.Store(o + j * 4);
                    }
                }
            }
        }

        for (; j < outputPixels; j++)
        {
            var x0 = j * 2 * 4;
            var x1 = Math.Min(j * 2 + 1, sourceWidth - 1) * 4;
            var o = j * 4;
            output[o] = (byte)((sums[x0] + sums[x1] + 2) >> 2);
            output[o + 1] = (byte)((sums[x0 + 1] + sums[x1 + 1] + 2) >> 2);
            output[o + 2] = (byte)((sums[x0 + 2] + sums[x1 + 2] + 2) >> 2);
            output[o + 3] = (byte)((sums[x0 + 3] + sums[x1 + 3] + 2) >> 2);
        }
    }
}
