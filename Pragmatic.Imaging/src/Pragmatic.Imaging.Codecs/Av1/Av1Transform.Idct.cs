// Follows rav1e (BSD-2-Clause, Copyright (c) 2017-2023 the rav1e contributors): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1;

internal static partial class Av1Transform
{
    // av1_idct16: the 8-point inverse on the even inputs, the odd ones through four stages of butterflies.
    private static void Idct16(ReadOnlySpan<int> input, Span<int> output)
    {
        Span<int> even = stackalloc int[8];
        Span<int> evenIn = [input[0], input[2], input[4], input[6], input[8], input[10], input[12], input[14]];
        Idct8(evenIn, even);

        ReadOnlySpan<int> s1 = [input[1], input[9], input[5], input[13], input[3], input[11], input[7], input[15]];
        Span<int> s2 =
        [
            Butterfly(Cos[60], s1[0], -Cos[4], s1[7]),
            Butterfly(Cos[28], s1[1], -Cos[36], s1[6]),
            Butterfly(Cos[44], s1[2], -Cos[20], s1[5]),
            Butterfly(Cos[12], s1[3], -Cos[52], s1[4]),
            Butterfly(Cos[52], s1[3], Cos[12], s1[4]),
            Butterfly(Cos[20], s1[2], Cos[44], s1[5]),
            Butterfly(Cos[36], s1[1], Cos[28], s1[6]),
            Butterfly(Cos[4], s1[0], Cos[60], s1[7]),
        ];
        Span<int> s3 =
        [
            Clamp16(s2[0] + s2[1]), Clamp16(s2[0] - s2[1]), Clamp16(-s2[2] + s2[3]), Clamp16(s2[2] + s2[3]),
            Clamp16(s2[4] + s2[5]), Clamp16(s2[4] - s2[5]), Clamp16(-s2[6] + s2[7]), Clamp16(s2[6] + s2[7]),
        ];
        Span<int> s4 =
        [
            s3[0],
            Butterfly(-Cos[16], s3[1], Cos[48], s3[6]),
            Butterfly(-Cos[48], s3[2], -Cos[16], s3[5]),
            s3[3],
            s3[4],
            Butterfly(-Cos[16], s3[2], Cos[48], s3[5]),
            Butterfly(Cos[48], s3[1], Cos[16], s3[6]),
            s3[7],
        ];
        Span<int> s5 =
        [
            Clamp16(s4[0] + s4[3]), Clamp16(s4[1] + s4[2]), Clamp16(s4[1] - s4[2]), Clamp16(s4[0] - s4[3]),
            Clamp16(-s4[4] + s4[7]), Clamp16(-s4[5] + s4[6]), Clamp16(s4[5] + s4[6]), Clamp16(s4[4] + s4[7]),
        ];
        Span<int> s6 =
        [
            s5[0],
            s5[1],
            Butterfly(-Cos[32], s5[2], Cos[32], s5[5]),
            Butterfly(-Cos[32], s5[3], Cos[32], s5[4]),
            Butterfly(Cos[32], s5[3], Cos[32], s5[4]),
            Butterfly(Cos[32], s5[2], Cos[32], s5[5]),
            s5[6],
            s5[7],
        ];

        for (var i = 0; i < 8; i++)
        {
            output[i] = Clamp16(even[i] + s6[7 - i]);
            output[15 - i] = Clamp16(even[i] - s6[7 - i]);
        }
    }

    // av1_idct32, stage by stage as rav1e writes it.
    private static void Idct32(ReadOnlySpan<int> input, Span<int> output)
    {
        Span<int> s1 = stackalloc int[32];
        ReadOnlySpan<byte> order =
        [
            0, 16, 8, 24, 4, 20, 12, 28, 2, 18, 10, 26, 6, 22, 14, 30,
            1, 17, 9, 25, 5, 21, 13, 29, 3, 19, 11, 27, 7, 23, 15, 31,
        ];
        for (var i = 0; i < 32; i++)
            s1[i] = input[order[i]];

        Span<int> s2 = stackalloc int[32];
        s1[..16].CopyTo(s2);
        // The sixteen odd inputs: Cos[62 - 4k] against Cos[2 + 4k] for k = 0..7, then mirrored.
        ReadOnlySpan<byte> high = [62, 30, 46, 14, 54, 22, 38, 6];
        ReadOnlySpan<byte> low = [2, 34, 18, 50, 10, 42, 26, 58];
        for (var k = 0; k < 8; k++)
        {
            s2[16 + k] = Butterfly(Cos[high[k]], s1[16 + k], -Cos[low[k]], s1[31 - k]);
            s2[31 - k] = Butterfly(Cos[low[k]], s1[16 + k], Cos[high[k]], s1[31 - k]);
        }

        Span<int> s3 = stackalloc int[32];
        s2[..8].CopyTo(s3);
        s3[8] = Butterfly(Cos[60], s2[8], -Cos[4], s2[15]);
        s3[9] = Butterfly(Cos[28], s2[9], -Cos[36], s2[14]);
        s3[10] = Butterfly(Cos[44], s2[10], -Cos[20], s2[13]);
        s3[11] = Butterfly(Cos[12], s2[11], -Cos[52], s2[12]);
        s3[12] = Butterfly(Cos[52], s2[11], Cos[12], s2[12]);
        s3[13] = Butterfly(Cos[20], s2[10], Cos[44], s2[13]);
        s3[14] = Butterfly(Cos[36], s2[9], Cos[28], s2[14]);
        s3[15] = Butterfly(Cos[4], s2[8], Cos[60], s2[15]);
        for (var k = 16; k < 32; k += 4)
        {
            s3[k] = Clamp16(s2[k] + s2[k + 1]);
            s3[k + 1] = Clamp16(s2[k] - s2[k + 1]);
            s3[k + 2] = Clamp16(-s2[k + 2] + s2[k + 3]);
            s3[k + 3] = Clamp16(s2[k + 2] + s2[k + 3]);
        }

        Span<int> s4 = stackalloc int[32];
        s3[..4].CopyTo(s4);
        s4[4] = Butterfly(Cos[56], s3[4], -Cos[8], s3[7]);
        s4[5] = Butterfly(Cos[24], s3[5], -Cos[40], s3[6]);
        s4[6] = Butterfly(Cos[40], s3[5], Cos[24], s3[6]);
        s4[7] = Butterfly(Cos[8], s3[4], Cos[56], s3[7]);
        for (var k = 8; k < 16; k += 4)
        {
            s4[k] = Clamp16(s3[k] + s3[k + 1]);
            s4[k + 1] = Clamp16(s3[k] - s3[k + 1]);
            s4[k + 2] = Clamp16(-s3[k + 2] + s3[k + 3]);
            s4[k + 3] = Clamp16(s3[k + 2] + s3[k + 3]);
        }

        s4[16] = s3[16];
        s4[17] = Butterfly(-Cos[8], s3[17], Cos[56], s3[30]);
        s4[18] = Butterfly(-Cos[56], s3[18], -Cos[8], s3[29]);
        s4[19] = s3[19];
        s4[20] = s3[20];
        s4[21] = Butterfly(-Cos[40], s3[21], Cos[24], s3[26]);
        s4[22] = Butterfly(-Cos[24], s3[22], -Cos[40], s3[25]);
        s4[23] = s3[23];
        s4[24] = s3[24];
        s4[25] = Butterfly(-Cos[40], s3[22], Cos[24], s3[25]);
        s4[26] = Butterfly(Cos[24], s3[21], Cos[40], s3[26]);
        s4[27] = s3[27];
        s4[28] = s3[28];
        s4[29] = Butterfly(-Cos[8], s3[18], Cos[56], s3[29]);
        s4[30] = Butterfly(Cos[56], s3[17], Cos[8], s3[30]);
        s4[31] = s3[31];

        Span<int> s5 = stackalloc int[32];
        s5[0] = Butterfly(Cos[32], s4[0], Cos[32], s4[1]);
        s5[1] = Butterfly(Cos[32], s4[0], -Cos[32], s4[1]);
        s5[2] = Butterfly(Cos[48], s4[2], -Cos[16], s4[3]);
        s5[3] = Butterfly(Cos[16], s4[2], Cos[48], s4[3]);
        s5[4] = Clamp16(s4[4] + s4[5]);
        s5[5] = Clamp16(s4[4] - s4[5]);
        s5[6] = Clamp16(-s4[6] + s4[7]);
        s5[7] = Clamp16(s4[6] + s4[7]);
        s5[8] = s4[8];
        s5[9] = Butterfly(-Cos[16], s4[9], Cos[48], s4[14]);
        s5[10] = Butterfly(-Cos[48], s4[10], -Cos[16], s4[13]);
        s5[11] = s4[11];
        s5[12] = s4[12];
        s5[13] = Butterfly(-Cos[16], s4[10], Cos[48], s4[13]);
        s5[14] = Butterfly(Cos[48], s4[9], Cos[16], s4[14]);
        s5[15] = s4[15];
        for (var k = 16; k < 32; k += 8)
        {
            s5[k] = Clamp16(s4[k] + s4[k + 3]);
            s5[k + 1] = Clamp16(s4[k + 1] + s4[k + 2]);
            s5[k + 2] = Clamp16(s4[k + 1] - s4[k + 2]);
            s5[k + 3] = Clamp16(s4[k] - s4[k + 3]);
            s5[k + 4] = Clamp16(-s4[k + 4] + s4[k + 7]);
            s5[k + 5] = Clamp16(-s4[k + 5] + s4[k + 6]);
            s5[k + 6] = Clamp16(s4[k + 5] + s4[k + 6]);
            s5[k + 7] = Clamp16(s4[k + 4] + s4[k + 7]);
        }

        Span<int> s6 = stackalloc int[32];
        s6[0] = Clamp16(s5[0] + s5[3]);
        s6[1] = Clamp16(s5[1] + s5[2]);
        s6[2] = Clamp16(s5[1] - s5[2]);
        s6[3] = Clamp16(s5[0] - s5[3]);
        s6[4] = s5[4];
        s6[5] = Butterfly(-Cos[32], s5[5], Cos[32], s5[6]);
        s6[6] = Butterfly(Cos[32], s5[5], Cos[32], s5[6]);
        s6[7] = s5[7];
        s6[8] = Clamp16(s5[8] + s5[11]);
        s6[9] = Clamp16(s5[9] + s5[10]);
        s6[10] = Clamp16(s5[9] - s5[10]);
        s6[11] = Clamp16(s5[8] - s5[11]);
        s6[12] = Clamp16(-s5[12] + s5[15]);
        s6[13] = Clamp16(-s5[13] + s5[14]);
        s6[14] = Clamp16(s5[13] + s5[14]);
        s6[15] = Clamp16(s5[12] + s5[15]);
        s6[16] = s5[16];
        s6[17] = s5[17];
        s6[18] = Butterfly(-Cos[16], s5[18], Cos[48], s5[29]);
        s6[19] = Butterfly(-Cos[16], s5[19], Cos[48], s5[28]);
        s6[20] = Butterfly(-Cos[48], s5[20], -Cos[16], s5[27]);
        s6[21] = Butterfly(-Cos[48], s5[21], -Cos[16], s5[26]);
        s6[22] = s5[22];
        s6[23] = s5[23];
        s6[24] = s5[24];
        s6[25] = s5[25];
        s6[26] = Butterfly(-Cos[16], s5[21], Cos[48], s5[26]);
        s6[27] = Butterfly(-Cos[16], s5[20], Cos[48], s5[27]);
        s6[28] = Butterfly(Cos[48], s5[19], Cos[16], s5[28]);
        s6[29] = Butterfly(Cos[48], s5[18], Cos[16], s5[29]);
        s6[30] = s5[30];
        s6[31] = s5[31];

        Span<int> s7 = stackalloc int[32];
        for (var k = 0; k < 4; k++)
        {
            s7[k] = Clamp16(s6[k] + s6[7 - k]);
            s7[7 - k] = Clamp16(s6[k] - s6[7 - k]);
        }

        s7[8] = s6[8];
        s7[9] = s6[9];
        s7[10] = Butterfly(-Cos[32], s6[10], Cos[32], s6[13]);
        s7[11] = Butterfly(-Cos[32], s6[11], Cos[32], s6[12]);
        s7[12] = Butterfly(Cos[32], s6[11], Cos[32], s6[12]);
        s7[13] = Butterfly(Cos[32], s6[10], Cos[32], s6[13]);
        s7[14] = s6[14];
        s7[15] = s6[15];
        for (var k = 0; k < 4; k++)
        {
            s7[16 + k] = Clamp16(s6[16 + k] + s6[23 - k]);
            s7[23 - k] = Clamp16(s6[16 + k] - s6[23 - k]);
            s7[24 + k] = Clamp16(-s6[24 + k] + s6[31 - k]);
            s7[31 - k] = Clamp16(s6[24 + k] + s6[31 - k]);
        }

        Span<int> s8 = stackalloc int[32];
        for (var k = 0; k < 8; k++)
        {
            s8[k] = Clamp16(s7[k] + s7[15 - k]);
            s8[15 - k] = Clamp16(s7[k] - s7[15 - k]);
        }

        s7.Slice(16, 4).CopyTo(s8[16..]);
        for (var k = 0; k < 4; k++)
        {
            s8[20 + k] = Butterfly(-Cos[32], s7[20 + k], Cos[32], s7[27 - k]);
            s8[27 - k] = Butterfly(Cos[32], s7[20 + k], Cos[32], s7[27 - k]);
        }

        s7.Slice(28, 4).CopyTo(s8[28..]);
        for (var k = 0; k < 16; k++)
        {
            output[k] = Clamp16(s8[k] + s8[31 - k]);
            output[31 - k] = Clamp16(s8[k] - s8[31 - k]);
        }
    }
}
