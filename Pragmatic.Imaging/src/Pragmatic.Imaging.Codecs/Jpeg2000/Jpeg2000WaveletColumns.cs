using System.Numerics;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The vertical half of the inverse wavelet, a strip of adjacent columns at a time: a row of the strip is one vector, so
///     each lifting step works on as many columns as a vector holds and reads memory row by row, not a column's samples a
///     stride apart. The arithmetic is <see cref="Jpeg2000Wavelet" />'s, column for column; the columns a whole vector does
///     not cover are left to it.
/// </summary>
internal static class Jpeg2000WaveletColumns
{
    private const float Alpha = -1.586134342059924f, Beta = -0.052980118572961f, Gamma = 0.882911075530934f, Delta = 0.443506852043971f;
    private const float K = 1.230174104914001f;

    /// <summary>
    ///     Lifts the 5/3 filter down the columns of <paramref name="buffer" /> from 0 to as many whole vectors as fit in
    ///     <paramref name="width" />, and returns how many columns that was.
    /// </summary>
    public static int Reversible(Span<int> buffer, int stride, int width, int height, int parity, Vector<int>[] strip)
    {
        var lanes = Vector<int>.Count;
        if (!Vector.IsHardwareAccelerated || height < 2)
            return 0;
        var done = width / lanes * lanes;
        var two = new Vector<int>(2);
        for (var x = 0; x < done; x += lanes)
        {
            Deinterleave(buffer, stride, x, height, parity, strip);
            for (var i = parity; i < height; i += 2)
                strip[i] -= Vector.ShiftRightArithmetic(At(strip, i - 1, height) + At(strip, i + 1, height) + two, 2);
            for (var i = 1 - parity; i < height; i += 2)
                strip[i] += Vector.ShiftRightArithmetic(At(strip, i - 1, height) + At(strip, i + 1, height), 1);
            for (var y = 0; y < height; y++)
                strip[y].CopyTo(buffer.Slice(y * stride + x, lanes));
        }

        return done;
    }

    /// <summary>The 9/7 filter, as <see cref="Reversible" /> lifts the 5/3.</summary>
    public static int Irreversible(Span<float> buffer, int stride, int width, int height, int parity, Vector<float>[] strip)
    {
        var lanes = Vector<float>.Count;
        if (!Vector.IsHardwareAccelerated || height < 2)
            return 0;
        var done = width / lanes * lanes;
        int even = parity, odd = 1 - parity;
        for (var x = 0; x < done; x += lanes)
        {
            Deinterleave(buffer, stride, x, height, parity, strip);
            for (var i = even; i < height; i += 2)
                strip[i] *= K;
            for (var i = odd; i < height; i += 2)
                strip[i] *= 1 / K;
            for (var i = even; i < height; i += 2)
                strip[i] -= Delta * (At(strip, i - 1, height) + At(strip, i + 1, height));
            for (var i = odd; i < height; i += 2)
                strip[i] -= Gamma * (At(strip, i - 1, height) + At(strip, i + 1, height));
            for (var i = even; i < height; i += 2)
                strip[i] -= Beta * (At(strip, i - 1, height) + At(strip, i + 1, height));
            for (var i = odd; i < height; i += 2)
                strip[i] -= Alpha * (At(strip, i - 1, height) + At(strip, i + 1, height));
            for (var y = 0; y < height; y++)
                strip[y].CopyTo(buffer.Slice(y * stride + x, lanes));
        }

        return done;
    }

    // The strip's rows into grid order: the low-pass rows on the positions of the grid's even samples, the high-pass ones
    // on the others.
    private static void Deinterleave<T>(Span<T> buffer, int stride, int x, int height, int parity, Vector<T>[] strip)
        where T : unmanaged
    {
        var lanes = Vector<T>.Count;
        var lows = (height + 1 - parity) / 2;
        for (var k = 0; k < lows; k++)
            strip[2 * k + parity] = new Vector<T>(buffer.Slice(k * stride + x, lanes));
        for (var k = 0; k < height - lows; k++)
            strip[2 * k + 1 - parity] = new Vector<T>(buffer.Slice((lows + k) * stride + x, lanes));
    }

    // Whole-sample symmetric extension (F.3.7).
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector<T> At<T>(Vector<T>[] strip, int i, int length)
        where T : unmanaged =>
        strip[i < 0 ? -i : i >= length ? 2 * (length - 1) - i : i];
}
