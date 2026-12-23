// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The inverse DCT of 4 to 64 points. libaom writes each size out stage by stage, but every stage of an n-point DCT
///     acts on its even half exactly as the n/2-point DCT of the even inputs does, and on its odd half independently,
///     until the last stage combines the two; so the even half recurses here, and the odd half is libaom's own stages.
/// </summary>
internal static partial class Av1InverseTransform
{
    // av1_cospi_arr_data at INV_COS_BIT, 12: cos(j * pi / 128) * 4096, rounded.
    private const int C1 = 4095, C2 = 4091, C3 = 4085, C4 = 4076, C5 = 4065, C6 = 4052, C7 = 4036, C8 = 4017;
    private const int C9 = 3996, C10 = 3973, C11 = 3948, C12 = 3920, C13 = 3889, C14 = 3857, C15 = 3822, C16 = 3784;
    private const int C17 = 3745, C18 = 3703, C19 = 3659, C20 = 3612, C21 = 3564, C22 = 3513, C23 = 3461, C24 = 3406;
    private const int C25 = 3349, C26 = 3290, C27 = 3229, C28 = 3166, C29 = 3102, C30 = 3035, C31 = 2967, C32 = 2896;
    private const int C33 = 2824, C34 = 2751, C35 = 2675, C36 = 2598, C37 = 2520, C38 = 2440, C39 = 2359, C40 = 2276;
    private const int C41 = 2191, C42 = 2106, C43 = 2019, C44 = 1931, C45 = 1842, C46 = 1751, C47 = 1660, C48 = 1567;
    private const int C49 = 1474, C50 = 1380, C51 = 1285, C52 = 1189, C53 = 1092, C54 = 995, C55 = 897, C56 = 799;
    private const int C57 = 700, C58 = 601, C59 = 501, C60 = 401, C61 = 301, C62 = 201, C63 = 101;

    /// <summary>
    ///     The bit reversal of 0 to 31 within 5 bits; reversed within fewer bits, a value is its entry shifted right by the
    ///     bits short of 5.
    /// </summary>
    private static ReadOnlySpan<byte> Reversed5 =>
    [
        0, 16, 8, 24, 4, 20, 12, 28, 2, 18, 10, 26, 6, 22, 14, 30,
        1, 17, 9, 25, 5, 21, 13, 29, 3, 19, 11, 27, 7, 23, 15, 31,
    ];

    /// <summary><c>av1_idct4</c> to <c>av1_idct64</c>, in place.</summary>
    [SkipLocalsInit]
    private static void InverseDct(Span<int> data, int range)
    {
        var n = data.Length;
        if (n == 2)
        {
            int x0 = data[0], x1 = data[1];
            data[0] = Btf(C32, x0, C32, x1);
            data[1] = Btf(C32, x0, -C32, x1);
            return;
        }

        var half = n >> 1;
        var unused = 5 - System.Numerics.BitOperations.Log2((uint)half);
        Span<int> even = stackalloc int[half];
        Span<int> a = stackalloc int[half];
        Span<int> b = stackalloc int[half];
        for (var i = 0; i < half; i++)
        {
            even[i] = data[2 * i];
            // libaom's first stage: the odd inputs in bit-reversed order.
            a[i] = data[2 * (Reversed5[i] >> unused) + 1];
        }

        InverseDct(even, range);
        var odd = n switch
        {
            4 => DctOdd2(a),
            8 => DctOdd4(a, b, range),
            16 => DctOdd8(a, b, range),
            32 => DctOdd16(a, b, range),
            _ => DctOdd32(a, b, range),
        };
        for (var i = 0; i < half; i++)
        {
            data[i] = Clamp(even[i] + odd[half - 1 - i], range);
            data[n - 1 - i] = Clamp(even[i] - odd[half - 1 - i], range);
        }
    }

    /// <summary><c>av1_idct4</c>'s odd half: its second stage.</summary>
    private static Span<int> DctOdd2(Span<int> a)
    {
        int x0 = a[0], x1 = a[1];
        a[0] = Btf(C48, x0, -C16, x1);
        a[1] = Btf(C16, x0, C48, x1);
        return a;
    }

    /// <summary><c>av1_idct8</c>'s odd half, from its second stage to the one before the last.</summary>
    private static Span<int> DctOdd4(Span<int> a, Span<int> b, int range)
    {
        b[0] = Btf(C56, a[0], -C8, a[3]);
        b[1] = Btf(C24, a[1], -C40, a[2]);
        b[2] = Btf(C40, a[1], C24, a[2]);
        b[3] = Btf(C8, a[0], C56, a[3]);

        a[0] = Clamp(b[0] + b[1], range);
        a[1] = Clamp(b[0] - b[1], range);
        a[2] = Clamp(-b[2] + b[3], range);
        a[3] = Clamp(b[2] + b[3], range);

        b[0] = a[0];
        b[1] = Btf(-C32, a[1], C32, a[2]);
        b[2] = Btf(C32, a[1], C32, a[2]);
        b[3] = a[3];
        return b;
    }
}
