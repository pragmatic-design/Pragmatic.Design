// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The inverse ADST of 4, 8 and 16 points, and the identity transforms of 4 to 32.</summary>
internal static partial class Av1InverseTransform
{
    // av1_sinpi_arr_data at 12 bits.
    private const int S1 = 1321, S2 = 2482, S3 = 3344, S4 = 3803;

    private static void InverseAdst(Span<int> data, int range)
    {
        switch (data.Length)
        {
            case 4:
                InverseAdst4(data);
                return;
            case 8:
            {
                Span<int> a = stackalloc int[8];
                Span<int> b = stackalloc int[8];
                // av1_iadst8's first stage.
                a[0] = data[7];
                a[1] = data[0];
                a[2] = data[5];
                a[3] = data[2];
                a[4] = data[3];
                a[5] = data[4];
                a[6] = data[1];
                a[7] = data[6];
                Adst8Stages(a, b, range).CopyTo(data);
                return;
            }
            default:
            {
                Span<int> a = stackalloc int[16];
                Span<int> b = stackalloc int[16];
                // av1_iadst16's first stage: the inputs alternately from the end and from the start.
                for (var i = 0; i < 8; i++)
                {
                    a[2 * i] = data[15 - 2 * i];
                    a[2 * i + 1] = data[2 * i];
                }

                Adst16Stages(a, b, range).CopyTo(data);
                return;
            }
        }
    }

    /// <summary><c>av1_iadst4</c>: no clamps; the products stay in 32 bits, as libaom's do.</summary>
    private static void InverseAdst4(Span<int> data)
    {
        int x0 = data[0], x1 = data[1], x2 = data[2], x3 = data[3];
        if ((x0 | x1 | x2 | x3) == 0)
            return;

        var s0 = S1 * x0;
        var s1 = S2 * x0;
        var s2 = S3 * x1;
        var s3 = S4 * x2;
        var s4 = S1 * x2;
        var s5 = S2 * x3;
        var s6 = S4 * x3;
        var s7 = x0 - x2 + x3;

        s0 += s3;
        s1 -= s4;
        s3 = s2;
        s2 = S3 * s7;
        s0 += s5;
        s1 -= s6;

        x0 = s0 + s3;
        x1 = s1 + s3;
        x2 = s2;
        x3 = s0 + s1 - s3;

        data[0] = RoundShift(x0, 12);
        data[1] = RoundShift(x1, 12);
        data[2] = RoundShift(x2, 12);
        data[3] = RoundShift(x3, 12);
    }

    /// <summary><c>av1_iidentity4_c</c> to <c>av1_iidentity32_c</c>: a scale by sqrt(2), 2, 2 sqrt(2) or 4.</summary>
    private static void InverseIdentity(Span<int> data)
    {
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = data.Length switch
            {
                4 => RoundShift((long)NewSqrt2 * data[i], 12),
                8 => (int)((long)data[i] * 2),
                16 => RoundShift((long)NewSqrt2 * 2 * data[i], 12),
                _ => (int)((long)data[i] * 4),
            };
        }
    }
}
