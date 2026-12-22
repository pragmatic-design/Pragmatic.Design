// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
// The stages are libaom's av1_inv_txfm1d.c, converted statement by statement: a and b are its output and step buffers.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

internal static partial class Av1InverseTransform
{
    /// <summary><c>av1_idct16</c>'s odd half, from its second stage to the one before the last.</summary>
    private static Span<int> DctOdd8(Span<int> a, Span<int> b, int range)
    {
        b[0] = Btf(C60, a[0], -C4, a[7]);
        b[1] = Btf(C28, a[1], -C36, a[6]);
        b[2] = Btf(C44, a[2], -C20, a[5]);
        b[3] = Btf(C12, a[3], -C52, a[4]);
        b[4] = Btf(C52, a[3], C12, a[4]);
        b[5] = Btf(C20, a[2], C44, a[5]);
        b[6] = Btf(C36, a[1], C28, a[6]);
        b[7] = Btf(C4, a[0], C60, a[7]);

        a[0] = Clamp(b[0] + b[1], range);
        a[1] = Clamp(b[0] - b[1], range);
        a[2] = Clamp(-b[2] + b[3], range);
        a[3] = Clamp(b[2] + b[3], range);
        a[4] = Clamp(b[4] + b[5], range);
        a[5] = Clamp(b[4] - b[5], range);
        a[6] = Clamp(-b[6] + b[7], range);
        a[7] = Clamp(b[6] + b[7], range);

        b[0] = a[0];
        b[1] = Btf(-C16, a[1], C48, a[6]);
        b[2] = Btf(-C48, a[2], -C16, a[5]);
        b[3] = a[3];
        b[4] = a[4];
        b[5] = Btf(-C16, a[2], C48, a[5]);
        b[6] = Btf(C48, a[1], C16, a[6]);
        b[7] = a[7];

        a[0] = Clamp(b[0] + b[3], range);
        a[1] = Clamp(b[1] + b[2], range);
        a[2] = Clamp(b[1] - b[2], range);
        a[3] = Clamp(b[0] - b[3], range);
        a[4] = Clamp(-b[4] + b[7], range);
        a[5] = Clamp(-b[5] + b[6], range);
        a[6] = Clamp(b[5] + b[6], range);
        a[7] = Clamp(b[4] + b[7], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = Btf(-C32, a[2], C32, a[5]);
        b[3] = Btf(-C32, a[3], C32, a[4]);
        b[4] = Btf(C32, a[3], C32, a[4]);
        b[5] = Btf(C32, a[2], C32, a[5]);
        b[6] = a[6];
        b[7] = a[7];
        return b;
    }

    /// <summary><c>av1_idct32</c>'s odd half, from its second stage to the one before the last.</summary>
    private static Span<int> DctOdd16(Span<int> a, Span<int> b, int range)
    {
        b[0] = Btf(C62, a[0], -C2, a[15]);
        b[1] = Btf(C30, a[1], -C34, a[14]);
        b[2] = Btf(C46, a[2], -C18, a[13]);
        b[3] = Btf(C14, a[3], -C50, a[12]);
        b[4] = Btf(C54, a[4], -C10, a[11]);
        b[5] = Btf(C22, a[5], -C42, a[10]);
        b[6] = Btf(C38, a[6], -C26, a[9]);
        b[7] = Btf(C6, a[7], -C58, a[8]);
        b[8] = Btf(C58, a[7], C6, a[8]);
        b[9] = Btf(C26, a[6], C38, a[9]);
        b[10] = Btf(C42, a[5], C22, a[10]);
        b[11] = Btf(C10, a[4], C54, a[11]);
        b[12] = Btf(C50, a[3], C14, a[12]);
        b[13] = Btf(C18, a[2], C46, a[13]);
        b[14] = Btf(C34, a[1], C30, a[14]);
        b[15] = Btf(C2, a[0], C62, a[15]);

        a[0] = Clamp(b[0] + b[1], range);
        a[1] = Clamp(b[0] - b[1], range);
        a[2] = Clamp(-b[2] + b[3], range);
        a[3] = Clamp(b[2] + b[3], range);
        a[4] = Clamp(b[4] + b[5], range);
        a[5] = Clamp(b[4] - b[5], range);
        a[6] = Clamp(-b[6] + b[7], range);
        a[7] = Clamp(b[6] + b[7], range);
        a[8] = Clamp(b[8] + b[9], range);
        a[9] = Clamp(b[8] - b[9], range);
        a[10] = Clamp(-b[10] + b[11], range);
        a[11] = Clamp(b[10] + b[11], range);
        a[12] = Clamp(b[12] + b[13], range);
        a[13] = Clamp(b[12] - b[13], range);
        a[14] = Clamp(-b[14] + b[15], range);
        a[15] = Clamp(b[14] + b[15], range);

        b[0] = a[0];
        b[1] = Btf(-C8, a[1], C56, a[14]);
        b[2] = Btf(-C56, a[2], -C8, a[13]);
        b[3] = a[3];
        b[4] = a[4];
        b[5] = Btf(-C40, a[5], C24, a[10]);
        b[6] = Btf(-C24, a[6], -C40, a[9]);
        b[7] = a[7];
        b[8] = a[8];
        b[9] = Btf(-C40, a[6], C24, a[9]);
        b[10] = Btf(C24, a[5], C40, a[10]);
        b[11] = a[11];
        b[12] = a[12];
        b[13] = Btf(-C8, a[2], C56, a[13]);
        b[14] = Btf(C56, a[1], C8, a[14]);
        b[15] = a[15];

        a[0] = Clamp(b[0] + b[3], range);
        a[1] = Clamp(b[1] + b[2], range);
        a[2] = Clamp(b[1] - b[2], range);
        a[3] = Clamp(b[0] - b[3], range);
        a[4] = Clamp(-b[4] + b[7], range);
        a[5] = Clamp(-b[5] + b[6], range);
        a[6] = Clamp(b[5] + b[6], range);
        a[7] = Clamp(b[4] + b[7], range);
        a[8] = Clamp(b[8] + b[11], range);
        a[9] = Clamp(b[9] + b[10], range);
        a[10] = Clamp(b[9] - b[10], range);
        a[11] = Clamp(b[8] - b[11], range);
        a[12] = Clamp(-b[12] + b[15], range);
        a[13] = Clamp(-b[13] + b[14], range);
        a[14] = Clamp(b[13] + b[14], range);
        a[15] = Clamp(b[12] + b[15], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = Btf(-C16, a[2], C48, a[13]);
        b[3] = Btf(-C16, a[3], C48, a[12]);
        b[4] = Btf(-C48, a[4], -C16, a[11]);
        b[5] = Btf(-C48, a[5], -C16, a[10]);
        b[6] = a[6];
        b[7] = a[7];
        b[8] = a[8];
        b[9] = a[9];
        b[10] = Btf(-C16, a[5], C48, a[10]);
        b[11] = Btf(-C16, a[4], C48, a[11]);
        b[12] = Btf(C48, a[3], C16, a[12]);
        b[13] = Btf(C48, a[2], C16, a[13]);
        b[14] = a[14];
        b[15] = a[15];

        a[0] = Clamp(b[0] + b[7], range);
        a[1] = Clamp(b[1] + b[6], range);
        a[2] = Clamp(b[2] + b[5], range);
        a[3] = Clamp(b[3] + b[4], range);
        a[4] = Clamp(b[3] - b[4], range);
        a[5] = Clamp(b[2] - b[5], range);
        a[6] = Clamp(b[1] - b[6], range);
        a[7] = Clamp(b[0] - b[7], range);
        a[8] = Clamp(-b[8] + b[15], range);
        a[9] = Clamp(-b[9] + b[14], range);
        a[10] = Clamp(-b[10] + b[13], range);
        a[11] = Clamp(-b[11] + b[12], range);
        a[12] = Clamp(b[11] + b[12], range);
        a[13] = Clamp(b[10] + b[13], range);
        a[14] = Clamp(b[9] + b[14], range);
        a[15] = Clamp(b[8] + b[15], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = a[2];
        b[3] = a[3];
        b[4] = Btf(-C32, a[4], C32, a[11]);
        b[5] = Btf(-C32, a[5], C32, a[10]);
        b[6] = Btf(-C32, a[6], C32, a[9]);
        b[7] = Btf(-C32, a[7], C32, a[8]);
        b[8] = Btf(C32, a[7], C32, a[8]);
        b[9] = Btf(C32, a[6], C32, a[9]);
        b[10] = Btf(C32, a[5], C32, a[10]);
        b[11] = Btf(C32, a[4], C32, a[11]);
        b[12] = a[12];
        b[13] = a[13];
        b[14] = a[14];
        b[15] = a[15];
        return b;
    }

    /// <summary><c>av1_iadst8</c> after its input permutation.</summary>
    private static Span<int> Adst8Stages(Span<int> a, Span<int> b, int range)
    {
        b[0] = Btf(C4, a[0], C60, a[1]);
        b[1] = Btf(C60, a[0], -C4, a[1]);
        b[2] = Btf(C20, a[2], C44, a[3]);
        b[3] = Btf(C44, a[2], -C20, a[3]);
        b[4] = Btf(C36, a[4], C28, a[5]);
        b[5] = Btf(C28, a[4], -C36, a[5]);
        b[6] = Btf(C52, a[6], C12, a[7]);
        b[7] = Btf(C12, a[6], -C52, a[7]);

        a[0] = Clamp(b[0] + b[4], range);
        a[1] = Clamp(b[1] + b[5], range);
        a[2] = Clamp(b[2] + b[6], range);
        a[3] = Clamp(b[3] + b[7], range);
        a[4] = Clamp(b[0] - b[4], range);
        a[5] = Clamp(b[1] - b[5], range);
        a[6] = Clamp(b[2] - b[6], range);
        a[7] = Clamp(b[3] - b[7], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = a[2];
        b[3] = a[3];
        b[4] = Btf(C16, a[4], C48, a[5]);
        b[5] = Btf(C48, a[4], -C16, a[5]);
        b[6] = Btf(-C48, a[6], C16, a[7]);
        b[7] = Btf(C16, a[6], C48, a[7]);

        a[0] = Clamp(b[0] + b[2], range);
        a[1] = Clamp(b[1] + b[3], range);
        a[2] = Clamp(b[0] - b[2], range);
        a[3] = Clamp(b[1] - b[3], range);
        a[4] = Clamp(b[4] + b[6], range);
        a[5] = Clamp(b[5] + b[7], range);
        a[6] = Clamp(b[4] - b[6], range);
        a[7] = Clamp(b[5] - b[7], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = Btf(C32, a[2], C32, a[3]);
        b[3] = Btf(C32, a[2], -C32, a[3]);
        b[4] = a[4];
        b[5] = a[5];
        b[6] = Btf(C32, a[6], C32, a[7]);
        b[7] = Btf(C32, a[6], -C32, a[7]);

        a[0] = b[0];
        a[1] = -b[4];
        a[2] = b[6];
        a[3] = -b[2];
        a[4] = b[3];
        a[5] = -b[7];
        a[6] = b[5];
        a[7] = -b[1];
        return a;
    }

    /// <summary><c>av1_iadst16</c> after its input permutation.</summary>
    private static Span<int> Adst16Stages(Span<int> a, Span<int> b, int range)
    {
        b[0] = Btf(C2, a[0], C62, a[1]);
        b[1] = Btf(C62, a[0], -C2, a[1]);
        b[2] = Btf(C10, a[2], C54, a[3]);
        b[3] = Btf(C54, a[2], -C10, a[3]);
        b[4] = Btf(C18, a[4], C46, a[5]);
        b[5] = Btf(C46, a[4], -C18, a[5]);
        b[6] = Btf(C26, a[6], C38, a[7]);
        b[7] = Btf(C38, a[6], -C26, a[7]);
        b[8] = Btf(C34, a[8], C30, a[9]);
        b[9] = Btf(C30, a[8], -C34, a[9]);
        b[10] = Btf(C42, a[10], C22, a[11]);
        b[11] = Btf(C22, a[10], -C42, a[11]);
        b[12] = Btf(C50, a[12], C14, a[13]);
        b[13] = Btf(C14, a[12], -C50, a[13]);
        b[14] = Btf(C58, a[14], C6, a[15]);
        b[15] = Btf(C6, a[14], -C58, a[15]);

        a[0] = Clamp(b[0] + b[8], range);
        a[1] = Clamp(b[1] + b[9], range);
        a[2] = Clamp(b[2] + b[10], range);
        a[3] = Clamp(b[3] + b[11], range);
        a[4] = Clamp(b[4] + b[12], range);
        a[5] = Clamp(b[5] + b[13], range);
        a[6] = Clamp(b[6] + b[14], range);
        a[7] = Clamp(b[7] + b[15], range);
        a[8] = Clamp(b[0] - b[8], range);
        a[9] = Clamp(b[1] - b[9], range);
        a[10] = Clamp(b[2] - b[10], range);
        a[11] = Clamp(b[3] - b[11], range);
        a[12] = Clamp(b[4] - b[12], range);
        a[13] = Clamp(b[5] - b[13], range);
        a[14] = Clamp(b[6] - b[14], range);
        a[15] = Clamp(b[7] - b[15], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = a[2];
        b[3] = a[3];
        b[4] = a[4];
        b[5] = a[5];
        b[6] = a[6];
        b[7] = a[7];
        b[8] = Btf(C8, a[8], C56, a[9]);
        b[9] = Btf(C56, a[8], -C8, a[9]);
        b[10] = Btf(C40, a[10], C24, a[11]);
        b[11] = Btf(C24, a[10], -C40, a[11]);
        b[12] = Btf(-C56, a[12], C8, a[13]);
        b[13] = Btf(C8, a[12], C56, a[13]);
        b[14] = Btf(-C24, a[14], C40, a[15]);
        b[15] = Btf(C40, a[14], C24, a[15]);

        a[0] = Clamp(b[0] + b[4], range);
        a[1] = Clamp(b[1] + b[5], range);
        a[2] = Clamp(b[2] + b[6], range);
        a[3] = Clamp(b[3] + b[7], range);
        a[4] = Clamp(b[0] - b[4], range);
        a[5] = Clamp(b[1] - b[5], range);
        a[6] = Clamp(b[2] - b[6], range);
        a[7] = Clamp(b[3] - b[7], range);
        a[8] = Clamp(b[8] + b[12], range);
        a[9] = Clamp(b[9] + b[13], range);
        a[10] = Clamp(b[10] + b[14], range);
        a[11] = Clamp(b[11] + b[15], range);
        a[12] = Clamp(b[8] - b[12], range);
        a[13] = Clamp(b[9] - b[13], range);
        a[14] = Clamp(b[10] - b[14], range);
        a[15] = Clamp(b[11] - b[15], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = a[2];
        b[3] = a[3];
        b[4] = Btf(C16, a[4], C48, a[5]);
        b[5] = Btf(C48, a[4], -C16, a[5]);
        b[6] = Btf(-C48, a[6], C16, a[7]);
        b[7] = Btf(C16, a[6], C48, a[7]);
        b[8] = a[8];
        b[9] = a[9];
        b[10] = a[10];
        b[11] = a[11];
        b[12] = Btf(C16, a[12], C48, a[13]);
        b[13] = Btf(C48, a[12], -C16, a[13]);
        b[14] = Btf(-C48, a[14], C16, a[15]);
        b[15] = Btf(C16, a[14], C48, a[15]);

        a[0] = Clamp(b[0] + b[2], range);
        a[1] = Clamp(b[1] + b[3], range);
        a[2] = Clamp(b[0] - b[2], range);
        a[3] = Clamp(b[1] - b[3], range);
        a[4] = Clamp(b[4] + b[6], range);
        a[5] = Clamp(b[5] + b[7], range);
        a[6] = Clamp(b[4] - b[6], range);
        a[7] = Clamp(b[5] - b[7], range);
        a[8] = Clamp(b[8] + b[10], range);
        a[9] = Clamp(b[9] + b[11], range);
        a[10] = Clamp(b[8] - b[10], range);
        a[11] = Clamp(b[9] - b[11], range);
        a[12] = Clamp(b[12] + b[14], range);
        a[13] = Clamp(b[13] + b[15], range);
        a[14] = Clamp(b[12] - b[14], range);
        a[15] = Clamp(b[13] - b[15], range);

        b[0] = a[0];
        b[1] = a[1];
        b[2] = Btf(C32, a[2], C32, a[3]);
        b[3] = Btf(C32, a[2], -C32, a[3]);
        b[4] = a[4];
        b[5] = a[5];
        b[6] = Btf(C32, a[6], C32, a[7]);
        b[7] = Btf(C32, a[6], -C32, a[7]);
        b[8] = a[8];
        b[9] = a[9];
        b[10] = Btf(C32, a[10], C32, a[11]);
        b[11] = Btf(C32, a[10], -C32, a[11]);
        b[12] = a[12];
        b[13] = a[13];
        b[14] = Btf(C32, a[14], C32, a[15]);
        b[15] = Btf(C32, a[14], -C32, a[15]);

        a[0] = b[0];
        a[1] = -b[8];
        a[2] = b[12];
        a[3] = -b[4];
        a[4] = b[6];
        a[5] = -b[14];
        a[6] = b[10];
        a[7] = -b[2];
        a[8] = b[3];
        a[9] = -b[11];
        a[10] = b[15];
        a[11] = -b[7];
        a[12] = b[5];
        a[13] = -b[13];
        a[14] = b[9];
        a[15] = -b[1];
        return a;
    }
}
