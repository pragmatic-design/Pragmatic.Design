using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     The lossless predictor transform, forward (RFC 9649, section 4.1): each block of the image takes the mode, of the fourteen,
///     whose residues are smallest, and each pixel becomes its residue. <see cref="Vp8LPredictor" /> inverts it.
/// </summary>
/// <remarks>
///     A residue's cost is judged by its size, the sum over the four channels of how far it is from zero, not by the entropy libwebp
///     estimates: small residues are what an entropy code writes in few bits, and the sum is cheap enough to try every mode on every
///     block. The encoder sees every pixel as it is, so no prediction waits on the one before it.
/// </remarks>
internal static class Vp8LForwardPredictor
{
    private const int Modes = 14;

    /// <summary>Mode 2, the pixel above: what a row of blocks starts preferring.</summary>
    private const int Above = 2;

    /// <summary>
    ///     Writes into <paramref name="residues" /> each pixel of <paramref name="argb" /> minus its prediction, and into
    ///     <paramref name="modes" /> each block's mode as the format's sub-image holds it: the mode in green, opaque.
    /// </summary>
    public static void Apply(ReadOnlySpan<uint> argb, Span<uint> residues, int width, int height, int bits, Span<uint> modes)
    {
        var blocksPerRow = Vp8LInverseTransforms.DivideRoundingUp(width, bits);
        var blockSize = 1 << bits;
        for (var top = 0; top < height; top += blockSize)
        {
            var bottom = Math.Min(top + blockSize, height);
            // A tie goes to the mode of the block to the left, so that a flat area keeps one mode and the mode image stays a run.
            var previous = Above;
            for (var left = 0; left < width; left += blockSize)
            {
                var right = Math.Min(left + blockSize, width);
                var best = Choose(argb, width, top, bottom, left, right, previous);
                previous = best;
                modes[(top >> bits) * blocksPerRow + (left >> bits)] = 0xFF000000 | ((uint)best << 8);
                for (var y = top; y < bottom; y++)
                {
                    for (var x = left; x < right; x++)
                    {
                        var i = y * width + x;
                        residues[i] = Vp8LInverseTransforms.Subtract(argb[i], Prediction(argb, width, x, y, i, best));
                    }
                }
            }
        }
    }

    private static int Choose(ReadOnlySpan<uint> argb, int width, int top, int bottom, int left, int right, int preferred)
    {
        var best = preferred;
        var bestCost = Cost(argb, width, top, bottom, left, right, preferred);
        for (var mode = 0; mode < Modes; mode++)
        {
            var cost = Cost(argb, width, top, bottom, left, right, mode);
            if (cost < bestCost)
                (best, bestCost) = (mode, cost);
        }

        return best;
    }

    private static long Cost(ReadOnlySpan<uint> argb, int width, int top, int bottom, int left, int right, int mode)
    {
        {
            long cost = 0;
            for (var y = Math.Max(top, 1); y < bottom; y++)
            {
                for (var x = Math.Max(left, 1); x < right; x++)
                {
                    var i = y * width + x;
                    cost += Size(Vp8LInverseTransforms.Subtract(argb[i], Predict(argb, width, i, mode)));
                }
            }

            return cost;
        }
    }

    /// <summary>The prediction of pixel (<paramref name="x" />, <paramref name="y" />): fixed on the first row and column, the block's mode elsewhere.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Prediction(ReadOnlySpan<uint> argb, int width, int x, int y, int i, int mode)
    {
        if (y == 0)
            return x == 0 ? 0xFF000000 : argb[i - 1];
        if (x == 0)
            return argb[i - width];
        return Predict(argb, width, i, mode);
    }

    /// <summary>
    ///     Mode <paramref name="mode" /> at pixel <paramref name="i" />, which is neither on the first row nor the first column. The
    ///     top-right pixel of the last column is, by memory position, the first of the row: the format defines it that way.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Predict(ReadOnlySpan<uint> p, int width, int i, int mode)
    {
        var left = p[i - 1];
        var up = p[i - width];
        var upRight = p[i - width + 1];
        var upLeft = p[i - width - 1];
        return mode switch
        {
            1 => left,
            2 => up,
            3 => upRight,
            4 => upLeft,
            5 => Vp8LPredictor.Average(Vp8LPredictor.Average(left, upRight), up),
            6 => Vp8LPredictor.Average(left, upLeft),
            7 => Vp8LPredictor.Average(left, up),
            8 => Vp8LPredictor.Average(upLeft, up),
            9 => Vp8LPredictor.Average(up, upRight),
            10 => Vp8LPredictor.Average(Vp8LPredictor.Average(left, upLeft), Vp8LPredictor.Average(up, upRight)),
            11 => Vp8LPredictor.Distance(up, upLeft) < Vp8LPredictor.Distance(left, upLeft) ? left : up,
            12 => Vp8LPredictor.ClampAddSubtractFull(left, up, upLeft),
            13 => Vp8LPredictor.ClampAddSubtractHalf(Vp8LPredictor.Average(left, up), upLeft),
            _ => 0xFF000000,
        };
    }

    /// <summary>How far a residue is from zero: each channel read as a signed byte, their magnitudes summed.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int Size(uint residue) =>
        Math.Abs((int)(sbyte)(residue >> 24)) + Math.Abs((int)(sbyte)(residue >> 16)) + Math.Abs((int)(sbyte)(residue >> 8)) + Math.Abs((int)(sbyte)residue);
}
