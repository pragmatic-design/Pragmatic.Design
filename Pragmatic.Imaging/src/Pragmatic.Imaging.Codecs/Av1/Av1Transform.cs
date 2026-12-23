// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The square transforms of AV1 the encoder codes, 4×4 to 32×32: the DCT, and up to 16×16 the ADST and the identity in
///     the pairs of the reduced intra set. Coefficients are held as rav1e and libaom hold them, by horizontal frequency
///     first: <c>coefficients[horizontal * n + vertical]</c>. The inverse is the specification's integer transform, the one
///     every decoder runs, so the encoder's reconstruction is the decoder's to the sample; the forward one only has to be
///     close, and is the inverse's own linear map inverted, so it is at the inverse's scale by construction.
/// </summary>
internal static partial class Av1Transform
{
    /// <summary>The widest transform.</summary>
    public const int MostSamples = 32;

    // The transform types of Tx_Type_Intra_Inv_Set2, by the symbol that codes them.
    public const int Idtx = 0;
    public const int DctDct = 1;
    public const int AdstAdst = 2;
    public const int AdstDct = 3;
    public const int DctAdst = 4;

    private const int Dct = 0;
    private const int Adst = 1;
    private const int Identity1D = 2;

    // cos(k * pi / 128) in Q12, k = 0..63: the specification's cos128 table.
    private static readonly int[] Cos =
    [
        4096, 4095, 4091, 4085, 4076, 4065, 4052, 4036, 4017, 3996, 3973, 3948, 3920, 3889, 3857, 3822,
        3784, 3745, 3703, 3659, 3612, 3564, 3513, 3461, 3406, 3349, 3290, 3229, 3166, 3102, 3035, 2967,
        2896, 2824, 2751, 2675, 2598, 2520, 2440, 2359, 2276, 2191, 2106, 2019, 1931, 1842, 1751, 1660,
        1567, 1474, 1380, 1285, 1189, 1092, 995, 897, 799, 700, 601, 501, 401, 301, 201, 101,
    ];

    // The rounding shift between the row and the column transforms (Transform_Row_Shift), by log2 of the size less two.
    private static ReadOnlySpan<byte> IntermediateShift => [0, 1, 2, 2];

    /// <summary>
    ///     Adds the inverse transform of <paramref name="coefficients" /> (dequantized) under <paramref name="txType" /> to
    ///     the <paramref name="n" />-square prediction at <paramref name="pixels" />, clipped to 8 bits: rows, the size's
    ///     rounding shift, columns, then a shift of four, each stage clamped to 16 bits as the specification clamps it.
    /// </summary>
    // Every buffer is written before it is read, so none is zeroed first.
    [SkipLocalsInit]
    public static void InverseAdd(ReadOnlySpan<int> coefficients, int n, int txType, Span<byte> pixels, int stride)
    {
        Span<int> buffer = stackalloc int[n * n];
        Span<int> input = stackalloc int[MostSamples];
        Span<int> output = stackalloc int[MostSamples];
        var rowKind = HorizontalKind(txType);
        var columnKind = VerticalKind(txType);
        for (var r = 0; r < n; r++)
        {
            var any = 0;
            for (var i = 0; i < n; i++)
                any |= input[i] = Clamp16(coefficients[(i * n) + r]);
            // Every 1D inverse maps zeros to zeros, each rounding of zero being zero: most rows past the last level are.
            if (any == 0)
                buffer.Slice(r * n, n).Clear();
            else
                Inverse(rowKind, input, buffer.Slice(r * n, n), n);
        }

        var shift = IntermediateShift[BitOperations.Log2((uint)n) - 2];
        for (var c = 0; c < n; c++)
        {
            for (var r = 0; r < n; r++)
                input[r] = Clamp16(RoundShift(buffer[(r * n) + c], shift));
            Inverse(columnKind, input, output, n);
            for (var r = 0; r < n; r++)
            {
                ref var pixel = ref pixels[(r * stride) + c];
                pixel = (byte)Math.Clamp(pixel + RoundShift(output[r], 4), 0, 255);
            }
        }
    }

    private static int VerticalKind(int txType) => txType switch
    {
        Idtx => Identity1D,
        AdstAdst or AdstDct => Adst,
        _ => Dct,
    };

    private static int HorizontalKind(int txType) => txType switch
    {
        Idtx => Identity1D,
        AdstAdst or DctAdst => Adst,
        _ => Dct,
    };

    private static void Inverse(int kind, ReadOnlySpan<int> input, Span<int> output, int n)
    {
        if (kind == Identity1D)
        {
            Identity(input, output, n);
            return;
        }

        switch (n)
        {
            case 4 when kind == Adst:
                Iadst4(input, output);
                break;
            case 4:
                Idct4(input[0], input[1], input[2], input[3], output);
                break;
            case 8 when kind == Adst:
                Iadst8(input, output);
                break;
            case 8:
                Idct8(input, output);
                break;
            case 16 when kind == Adst:
                Iadst16(input, output);
                break;
            case 16:
                Idct16(input, output);
                break;
            default:
                Idct32(input, output);
                break;
        }
    }

    private static void Idct4(int i0, int i1, int i2, int i3, Span<int> output)
    {
        var s0 = Butterfly(Cos[32], i0, Cos[32], i2);
        var s1 = Butterfly(Cos[32], i0, -Cos[32], i2);
        var s2 = Butterfly(Cos[48], i1, -Cos[16], i3);
        var s3 = Butterfly(Cos[16], i1, Cos[48], i3);
        output[0] = Clamp16(s0 + s3);
        output[1] = Clamp16(s1 + s2);
        output[2] = Clamp16(s1 - s2);
        output[3] = Clamp16(s0 - s3);
    }

    private static void Idct8(ReadOnlySpan<int> input, Span<int> output)
    {
        Span<int> even = stackalloc int[4];
        Idct4(input[0], input[2], input[4], input[6], even);

        var a0 = Butterfly(Cos[56], input[1], -Cos[8], input[7]);
        var a1 = Butterfly(Cos[24], input[5], -Cos[40], input[3]);
        var a2 = Butterfly(Cos[40], input[5], Cos[24], input[3]);
        var a3 = Butterfly(Cos[8], input[1], Cos[56], input[7]);

        var b0 = Clamp16(a0 + a1);
        var b1 = Clamp16(a0 - a1);
        var b2 = Clamp16(-a2 + a3);
        var b3 = Clamp16(a2 + a3);

        var c1 = Butterfly(-Cos[32], b1, Cos[32], b2);
        var c2 = Butterfly(Cos[32], b1, Cos[32], b2);

        output[0] = Clamp16(even[0] + b3);
        output[1] = Clamp16(even[1] + c2);
        output[2] = Clamp16(even[2] + c1);
        output[3] = Clamp16(even[3] + b0);
        output[4] = Clamp16(even[3] - b0);
        output[5] = Clamp16(even[2] - c1);
        output[6] = Clamp16(even[1] - c2);
        output[7] = Clamp16(even[0] - b3);
    }

    private static int Butterfly(int w0, int in0, int w1, int in1) => RoundShift(unchecked((w0 * in0) + (w1 * in1)), 12);

    private static int RoundShift(int value, int bits) => bits == 0 ? value : (value + (1 << (bits - 1))) >> bits;

    private static int Clamp16(int value) => Math.Clamp(value, short.MinValue, short.MaxValue);
}
