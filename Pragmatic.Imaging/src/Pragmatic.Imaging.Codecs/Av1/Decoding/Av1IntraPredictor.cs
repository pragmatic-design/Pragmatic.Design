// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's 8-bit intra predictors (<c>aom_dsp/intrapred.c</c> and the directional and filter ones of
///     <c>reconintra.c</c>). The edges are libaom's <c>above_data</c> and <c>left_data</c>: the first sample of the row above
///     the block, or of the column to its left, sits at <see cref="Origin" />, with the corner and the upsampled samples
///     before it.
/// </summary>
internal static partial class Av1IntraPredictor
{
    /// <summary>Where an edge's first sample sits in its buffer, libaom's <c>above_data + 16</c>.</summary>
    public const int Origin = 16;

    /// <summary>libaom's <c>NUM_INTRA_NEIGHBOUR_PIXELS</c>: the length of an edge buffer.</summary>
    public const int EdgeLength = 64 * 2 + 32;

    public const int DcPred = 0;
    public const int VPred = 1;
    public const int HPred = 2;
    public const int D67Pred = 8;
    public const int SmoothPred = 9;
    public const int SmoothVPred = 10;
    public const int SmoothHPred = 11;
    public const int PaethPred = 12;

    /// <summary><c>smooth_weights</c>: the weights of a side of 4, 8, 16, 32 and 64, one after the other from <c>side - 4</c>.</summary>
    private static ReadOnlySpan<byte> SmoothWeights =>
    [
        255, 149, 85, 64,
        255, 197, 146, 105, 73, 50, 37, 32,
        255, 225, 196, 170, 145, 123, 102, 84, 68, 54, 43, 33, 26, 20, 17, 16,
        255, 240, 225, 210, 196, 182, 169, 157, 145, 133, 122, 111, 101, 92, 83, 74,
        66, 59, 52, 45, 39, 34, 29, 25, 21, 17, 14, 12, 10, 9, 8, 8,
        255, 248, 240, 233, 225, 218, 210, 203, 196, 189, 182, 176, 169, 163, 156,
        150, 144, 138, 133, 127, 121, 116, 111, 106, 101, 96, 91, 86, 82, 77, 73, 69,
        65, 61, 57, 54, 50, 47, 44, 41, 38, 35, 32, 29, 27, 25, 22, 20, 18, 16, 15,
        13, 12, 10, 9, 8, 7, 6, 6, 5, 5, 4, 4, 4,
    ];

    /// <summary>
    ///     <c>dc_pred[haveLeft][haveTop]</c>: 128 with neither edge, the mean of the one there is, or of both; libaom divides
    ///     the sum of a rectangle's two edges by multiplying, which this does the same way.
    /// </summary>
    public static void Dc(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left, bool haveLeft, bool haveTop)
    {
        int value;
        if (!haveLeft && !haveTop)
        {
            value = 128;
        }
        else if (!haveLeft)
        {
            value = (Sum(above.Slice(Origin, w)) + (w >> 1)) / w;
        }
        else if (!haveTop)
        {
            value = (Sum(left.Slice(Origin, h)) + (h >> 1)) / h;
        }
        else
        {
            var sum = Sum(above.Slice(Origin, w)) + Sum(left.Slice(Origin, h));
            if (w == h)
            {
                value = (sum + ((w + h) >> 1)) / (w + h);
            }
            else
            {
                var shift = System.Numerics.BitOperations.Log2((uint)Math.Min(w, h));
                var multiplier = Math.Max(w, h) == 2 * Math.Min(w, h) ? 0x5556 : 0x3334;
                value = ((sum + ((w + h) >> 1)) >> shift) * multiplier >> 16;
            }
        }

        Fill(dst, stride, w, h, (byte)value);
    }

    public static void Vertical(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above)
    {
        for (var r = 0; r < h; r++)
            above.Slice(Origin, w).CopyTo(dst[(r * stride)..]);
    }

    public static void Horizontal(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> left)
    {
        for (var r = 0; r < h; r++)
            dst.Slice(r * stride, w).Fill(left[Origin + r]);
    }

    public static void Paeth(Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left)
    {
        int topLeft = above[Origin - 1];
        for (var r = 0; r < h; r++)
        for (var c = 0; c < w; c++)
        {
            int l = left[Origin + r], t = above[Origin + c];
            var b = t + l - topLeft;
            int pLeft = Math.Abs(b - l), pTop = Math.Abs(b - t), pTopLeft = Math.Abs(b - topLeft);
            dst[r * stride + c] = (byte)(pLeft <= pTop && pLeft <= pTopLeft ? l : pTop <= pTopLeft ? t : topLeft);
        }
    }

    /// <summary><c>smooth_predictor</c>, <c>smooth_v_predictor</c> or <c>smooth_h_predictor</c> as <paramref name="mode" /> says.</summary>
    public static void Smooth(int mode, Span<byte> dst, int stride, int w, int h, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left)
    {
        int below = left[Origin + h - 1], right = above[Origin + w - 1];
        var weightsW = SmoothWeights[(w - 4)..];
        var weightsH = SmoothWeights[(h - 4)..];
        for (var r = 0; r < h; r++)
        for (var c = 0; c < w; c++)
        {
            int wh = weightsH[r], ww = weightsW[c];
            int top = above[Origin + c], side = left[Origin + r];
            dst[r * stride + c] = mode switch
            {
                SmoothPred => (byte)((wh * top + (256 - wh) * below + ww * side + (256 - ww) * right + 256) >> 9),
                SmoothVPred => (byte)((wh * top + (256 - wh) * below + 128) >> 8),
                _ => (byte)((ww * side + (256 - ww) * right + 128) >> 8),
            };
        }
    }

    public static void Fill(Span<byte> dst, int stride, int w, int h, byte value)
    {
        for (var r = 0; r < h; r++)
            dst.Slice(r * stride, w).Fill(value);
    }

    private static int Sum(ReadOnlySpan<byte> samples)
    {
        var sum = 0;
        foreach (var s in samples)
            sum += s;
        return sum;
    }
}
