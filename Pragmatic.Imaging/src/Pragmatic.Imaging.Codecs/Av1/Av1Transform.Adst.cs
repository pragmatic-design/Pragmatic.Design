// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

internal static partial class Av1Transform
{
    // sin(k * pi / 9) * 2 * sqrt(2) / 3 in Q12, k = 1..4: the specification's SINPI table.
    private static readonly int[] Sinpi = [0, 1321, 2482, 3344, 3803];

    // av1_iadst4: no clamping, every product rounded once at the end.
    private static void Iadst4(ReadOnlySpan<int> input, Span<int> output)
    {
        var x0 = input[0];
        var x1 = input[1];
        var x2 = input[2];
        var x3 = input[3];
        var s0 = (Sinpi[1] * x0) + (Sinpi[4] * x2) + (Sinpi[2] * x3);
        var s1 = (Sinpi[2] * x0) - (Sinpi[1] * x2) - (Sinpi[4] * x3);
        var s2 = Sinpi[3] * (x0 - x2 + x3);
        var s3 = Sinpi[3] * x1;
        output[0] = RoundShift(s0 + s3, 12);
        output[1] = RoundShift(s1 + s3, 12);
        output[2] = RoundShift(s2, 12);
        output[3] = RoundShift(s0 + s1 - s3, 12);
    }

    // av1_iadst8.
    private static void Iadst8(ReadOnlySpan<int> input, Span<int> output)
    {
        Span<int> a =
        [
            Butterfly(Cos[4], input[7], Cos[60], input[0]),
            Butterfly(Cos[60], input[7], -Cos[4], input[0]),
            Butterfly(Cos[20], input[5], Cos[44], input[2]),
            Butterfly(Cos[44], input[5], -Cos[20], input[2]),
            Butterfly(Cos[36], input[3], Cos[28], input[4]),
            Butterfly(Cos[28], input[3], -Cos[36], input[4]),
            Butterfly(Cos[52], input[1], Cos[12], input[6]),
            Butterfly(Cos[12], input[1], -Cos[52], input[6]),
        ];
        Span<int> b = stackalloc int[8];
        for (var i = 0; i < 4; i++)
        {
            b[i] = Clamp16(a[i] + a[i + 4]);
            b[i + 4] = Clamp16(a[i] - a[i + 4]);
        }

        Span<int> c =
        [
            b[0], b[1], b[2], b[3],
            Butterfly(Cos[16], b[4], Cos[48], b[5]),
            Butterfly(Cos[48], b[4], -Cos[16], b[5]),
            Butterfly(-Cos[48], b[6], Cos[16], b[7]),
            Butterfly(Cos[16], b[6], Cos[48], b[7]),
        ];
        Span<int> d =
        [
            Clamp16(c[0] + c[2]), Clamp16(c[1] + c[3]), Clamp16(c[0] - c[2]), Clamp16(c[1] - c[3]),
            Clamp16(c[4] + c[6]), Clamp16(c[5] + c[7]), Clamp16(c[4] - c[6]), Clamp16(c[5] - c[7]),
        ];
        Span<int> e =
        [
            d[0], d[1],
            Butterfly(Cos[32], d[2], Cos[32], d[3]),
            Butterfly(Cos[32], d[2], -Cos[32], d[3]),
            d[4], d[5],
            Butterfly(Cos[32], d[6], Cos[32], d[7]),
            Butterfly(Cos[32], d[6], -Cos[32], d[7]),
        ];
        output[0] = e[0];
        output[1] = -e[4];
        output[2] = e[6];
        output[3] = -e[2];
        output[4] = e[3];
        output[5] = -e[7];
        output[6] = e[5];
        output[7] = -e[1];
    }

    // av1_iadst16.
    private static void Iadst16(ReadOnlySpan<int> input, Span<int> output)
    {
        ReadOnlySpan<byte> order = [15, 0, 13, 2, 11, 4, 9, 6, 7, 8, 5, 10, 3, 12, 1, 14];
        ReadOnlySpan<byte> first = [2, 10, 18, 26, 34, 42, 50, 58];
        Span<int> a = stackalloc int[16];
        for (var k = 0; k < 8; k++)
        {
            var x = input[order[2 * k]];
            var y = input[order[(2 * k) + 1]];
            a[2 * k] = Butterfly(Cos[first[k]], x, Cos[64 - first[k]], y);
            a[(2 * k) + 1] = Butterfly(Cos[64 - first[k]], x, -Cos[first[k]], y);
        }

        Span<int> b = stackalloc int[16];
        for (var i = 0; i < 8; i++)
        {
            b[i] = Clamp16(a[i] + a[i + 8]);
            b[i + 8] = Clamp16(a[i] - a[i + 8]);
        }

        Span<int> c = stackalloc int[16];
        b[..8].CopyTo(c);
        c[8] = Butterfly(Cos[8], b[8], Cos[56], b[9]);
        c[9] = Butterfly(Cos[56], b[8], -Cos[8], b[9]);
        c[10] = Butterfly(Cos[40], b[10], Cos[24], b[11]);
        c[11] = Butterfly(Cos[24], b[10], -Cos[40], b[11]);
        c[12] = Butterfly(-Cos[56], b[12], Cos[8], b[13]);
        c[13] = Butterfly(Cos[8], b[12], Cos[56], b[13]);
        c[14] = Butterfly(-Cos[24], b[14], Cos[40], b[15]);
        c[15] = Butterfly(Cos[40], b[14], Cos[24], b[15]);

        Span<int> d = stackalloc int[16];
        for (var half = 0; half < 16; half += 8)
        {
            for (var i = 0; i < 4; i++)
            {
                d[half + i] = Clamp16(c[half + i] + c[half + i + 4]);
                d[half + i + 4] = Clamp16(c[half + i] - c[half + i + 4]);
            }
        }

        Span<int> e = stackalloc int[16];
        d.CopyTo(e);
        for (var at = 4; at < 16; at += 8)
        {
            e[at] = Butterfly(Cos[16], d[at], Cos[48], d[at + 1]);
            e[at + 1] = Butterfly(Cos[48], d[at], -Cos[16], d[at + 1]);
            e[at + 2] = Butterfly(-Cos[48], d[at + 2], Cos[16], d[at + 3]);
            e[at + 3] = Butterfly(Cos[16], d[at + 2], Cos[48], d[at + 3]);
        }

        Span<int> f = stackalloc int[16];
        for (var at = 0; at < 16; at += 4)
        {
            f[at] = Clamp16(e[at] + e[at + 2]);
            f[at + 1] = Clamp16(e[at + 1] + e[at + 3]);
            f[at + 2] = Clamp16(e[at] - e[at + 2]);
            f[at + 3] = Clamp16(e[at + 1] - e[at + 3]);
        }

        Span<int> g = stackalloc int[16];
        f.CopyTo(g);
        for (var at = 2; at < 16; at += 4)
        {
            g[at] = Butterfly(Cos[32], f[at], Cos[32], f[at + 1]);
            g[at + 1] = Butterfly(Cos[32], f[at], -Cos[32], f[at + 1]);
        }

        ReadOnlySpan<byte> from = [0, 8, 12, 4, 6, 14, 10, 2, 3, 11, 15, 7, 5, 13, 9, 1];
        for (var i = 0; i < 16; i++)
            output[i] = (i & 1) == 0 ? g[from[i]] : -g[from[i]];
    }

    // av1_iidentity4 to av1_iidentity32: sqrt(2), 2, 2 sqrt(2) and 4 times the input.
    private static void Identity(ReadOnlySpan<int> input, Span<int> output, int n)
    {
        for (var i = 0; i < n; i++)
        {
            output[i] = n switch
            {
                4 => RoundShift(5793 * input[i], 12),
                8 => 2 * input[i],
                16 => RoundShift(2 * 5793 * input[i], 12),
                _ => 4 * input[i],
            };
        }
    }
}
