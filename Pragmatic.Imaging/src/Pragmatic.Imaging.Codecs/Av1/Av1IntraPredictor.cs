using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The intra predictions of AV1 (7.11.2) the encoder chooses from, for a square block of 4 to 32 samples, read from the
///     reconstruction around it as the decoder reads it. The sequence header turns the intra edge filter on, so a
///     directional prediction first smooths, and for a small block upsamples, the edges it reads, as the decoder does
///     (<see cref="Decoding.Av1IntraEdges" />). Only the angles strictly between 90 and 180 degrees are predicted besides
///     the two plain copies: they read the row above and the column to the left and nothing past them, so the encoder
///     never has to know which samples above-right and below-left the decoder considers available.
/// </summary>
internal static class Av1IntraPredictor
{
    public const int Dc = 0;
    public const int Vertical = 1;
    public const int Horizontal = 2;
    public const int D135 = 4;
    public const int D113 = 5;
    public const int D157 = 6;
    public const int Smooth = 9;
    public const int SmoothVertical = 10;
    public const int SmoothHorizontal = 11;
    public const int Paeth = 12;

    /// <summary>The widest block predicted.</summary>
    public const int MostSamples = 32;

    // Sm_Weights_Tx_4x4 to Sm_Weights_Tx_32x32, each at the offset of its size.
    private static ReadOnlySpan<byte> Weights =>
    [
        0, 0, 0, 0,
        255, 149, 85, 64,
        255, 197, 146, 105, 73, 50, 37, 32,
        255, 225, 196, 170, 145, 123, 102, 84, 68, 54, 43, 33, 26, 20, 17, 16,
        255, 240, 225, 210, 196, 182, 169, 157, 145, 133, 122, 111, 101, 92, 83, 74,
        66, 59, 52, 45, 39, 34, 29, 25, 21, 17, 14, 12, 10, 9, 8, 8,
    ];

    // Base angle of each directional mode, in degrees, by mode (Mode_To_Angle).
    private static ReadOnlySpan<byte> BaseAngle => [0, 90, 180, 45, 135, 113, 157, 203, 67];

    /// <summary>A prediction: a mode and, for a directional one, its angle delta in the three bits above it.</summary>
    public static int With(int mode, int angleDelta) => mode | ((angleDelta & 7) << 4);

    /// <summary>The intra mode of a prediction.</summary>
    public static int ModeOf(int prediction) => prediction & 15;

    /// <summary>The angle delta of a prediction, -3 to 3.</summary>
    public static int AngleDeltaOf(int prediction) => (((prediction >> 4) & 7) ^ 4) - 4;

    /// <summary>Whether a mode codes an angle delta.</summary>
    public static bool IsDirectional(int mode) => mode is >= Vertical and < Smooth;

    /// <summary>Whether a mode is one of the three smooth ones, which soften the edge filter of the blocks beside it.</summary>
    public static bool IsSmooth(int mode) => mode is Smooth or SmoothVertical or SmoothHorizontal;

    /// <summary>
    ///     The prediction <paramref name="predictionId" /> (<see cref="With" />) for the <paramref name="n" />-square block at
    ///     (<paramref name="x" />, <paramref name="y" />), 4 to 32 samples, row-major into <paramref name="prediction" />.
    ///     <paramref name="smoothNeighbour" /> is whether the block above or the one to the left predicts with a smooth mode
    ///     in this plane (<c>get_intra_edge_filter_type</c>), which the edge filter of a directional prediction reads.
    /// </summary>
    public static void Predict(
        int predictionId, ReadOnlySpan<byte> plane, int stride, int x, int y, int n, bool haveAbove, bool haveLeft,
        bool smoothNeighbour, Span<byte> prediction)
    {
        var mode = ModeOf(predictionId);
        Span<int> above = stackalloc int[MostSamples];
        Span<int> left = stackalloc int[MostSamples];
        if (haveAbove)
        {
            var row = plane.Slice(((y - 1) * stride) + x, n);
            for (var i = 0; i < n; i++)
                above[i] = row[i];
        }
        else
        {
            above[..n].Fill(haveLeft ? plane[(y * stride) + x - 1] : 127);
        }

        if (haveLeft)
        {
            for (var i = 0; i < n; i++)
                left[i] = plane[((y + i) * stride) + x - 1];
        }
        else
        {
            left[..n].Fill(haveAbove ? plane[((y - 1) * stride) + x] : 129);
        }

        var corner = haveAbove && haveLeft ? plane[((y - 1) * stride) + x - 1]
            : haveAbove ? plane[((y - 1) * stride) + x]
            : haveLeft ? plane[(y * stride) + x - 1]
            : 128;

        var angle = IsDirectional(mode) ? BaseAngle[mode] + (3 * AngleDeltaOf(predictionId)) : 0;
        if (angle is > 90 and < 180)
        {
            Directional(angle, above, left, corner, n, haveAbove, haveLeft, smoothNeighbour, prediction);
            return;
        }

        if (angle is not (0 or 90 or 180))
            throw new ArgumentOutOfRangeException(nameof(predictionId), "Only angles from 90 to 180 degrees are predicted.");

        switch (mode)
        {
            case Dc:
                prediction[..(n * n)].Fill(DcValue(above, left, n, haveAbove, haveLeft));
                break;
            case Vertical:
                for (var r = 0; r < n; r++)
                {
                    for (var c = 0; c < n; c++)
                        prediction[(r * n) + c] = (byte)above[c];
                }

                break;
            case Horizontal:
                for (var r = 0; r < n; r++)
                    prediction.Slice(r * n, n).Fill((byte)left[r]);
                break;
            case Paeth:
                for (var r = 0; r < n; r++)
                    PaethRow(above[..n], left[r], corner, prediction.Slice(r * n, n));
                break;
            default:
                SmoothValues(mode, above, left, n, prediction);
                break;
        }
    }

    // 7.11.2.4 for 90 < pAngle < 180, the edges prepared as build_directional_and_filter_intra_predictors prepares them
    // with the edge filter on: the corner smoothed from its two neighbours once the block is 16 wide or more, then each
    // edge that has decoded samples smoothed at the strength its size and angle select, and a small block's edges
    // upsampled. The predictor itself is the decoder's (zone 2), so the two cannot disagree on a sample.
    private static void Directional(
        int angle, ReadOnlySpan<int> above, ReadOnlySpan<int> left, int corner, int n, bool haveAbove, bool haveLeft,
        bool smoothNeighbour, Span<byte> prediction)
    {
        const int origin = Decoding.Av1IntraPredictor.Origin;
        Span<byte> aboveEdge = stackalloc byte[origin + (2 * MostSamples) + 1];
        Span<byte> leftEdge = stackalloc byte[origin + (2 * MostSamples) + 1];
        for (var i = 0; i < n; i++)
        {
            aboveEdge[origin + i] = (byte)above[i];
            leftEdge[origin + i] = (byte)left[i];
        }

        aboveEdge[origin - 1] = (byte)corner;
        leftEdge[origin - 1] = (byte)corner;
        if (n + n >= 24)
        {
            var filtered = (byte)(((leftEdge[origin] * 5) + (corner * 6) + (aboveEdge[origin] * 5) + 8) >> 4);
            aboveEdge[origin - 1] = filtered;
            leftEdge[origin - 1] = filtered;
        }

        if (haveAbove)
            Decoding.Av1IntraEdges.FilterEdge(aboveEdge.Slice(origin - 1, n + 1), Decoding.Av1IntraEdges.FilterStrength(n, n, angle - 90, smoothNeighbour));
        if (haveLeft)
            Decoding.Av1IntraEdges.FilterEdge(leftEdge.Slice(origin - 1, n + 1), Decoding.Av1IntraEdges.FilterStrength(n, n, angle - 180, smoothNeighbour));

        var upsampleAbove = Decoding.Av1IntraEdges.UseUpsample(n, n, angle - 90, smoothNeighbour);
        if (upsampleAbove)
            Decoding.Av1IntraEdges.Upsample(aboveEdge, origin, n);
        var upsampleLeft = Decoding.Av1IntraEdges.UseUpsample(n, n, angle - 180, smoothNeighbour);
        if (upsampleLeft)
            Decoding.Av1IntraEdges.Upsample(leftEdge, origin, n);

        Decoding.Av1IntraPredictor.Directional(prediction, n, n, n, aboveEdge, leftEdge, upsampleAbove, upsampleLeft, angle);
    }

    private static byte DcValue(ReadOnlySpan<int> above, ReadOnlySpan<int> left, int n, bool haveAbove, bool haveLeft)
    {
        var log2 = System.Numerics.BitOperations.Log2((uint)n);
        var sum = 0;
        if (haveAbove && haveLeft)
        {
            for (var i = 0; i < n; i++)
                sum += above[i] + left[i];
            return (byte)((sum + n) >> (log2 + 1));
        }

        if (haveAbove || haveLeft)
        {
            var edge = haveAbove ? above : left;
            for (var i = 0; i < n; i++)
                sum += edge[i];
            return (byte)((sum + (n >> 1)) >> log2);
        }

        return 128;
    }

    // A row of Paeth predictions: integers and comparisons, so eight lanes at a time give what PaethValue gives one at a time.
    private static void PaethRow(ReadOnlySpan<int> above, int left, int corner, Span<byte> row)
    {
        var c = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var leftLanes = Vector128.Create(left);
            var cornerLanes = Vector128.Create(corner);
            // pTop does not depend on the column: |base - top| is |left - corner|.
            var pTop = Vector128.Create(Math.Abs(left - corner));
            for (; c + 8 <= row.Length; c += 8)
            {
                var low = PaethLanes(Vector128.Create(above.Slice(c, 4)), leftLanes, cornerLanes, pTop);
                var high = PaethLanes(Vector128.Create(above.Slice(c + 4, 4)), leftLanes, cornerLanes, pTop);
                var words = Vector128.Narrow(low.AsUInt32(), high.AsUInt32());
                BinaryPrimitives.WriteUInt64LittleEndian(row[c..], Vector128.Narrow(words, words).AsUInt64().ToScalar());
            }
        }

        for (; c < row.Length; c++)
            row[c] = (byte)PaethValue(above[c], left, corner);
    }

    private static Vector128<int> PaethLanes(Vector128<int> top, Vector128<int> left, Vector128<int> corner, Vector128<int> pTop)
    {
        var pLeft = Vector128.Abs(top - corner);
        var pCorner = Vector128.Abs(top + left - corner - corner);
        var takeLeft = Vector128.LessThanOrEqual(pLeft, pTop) & Vector128.LessThanOrEqual(pLeft, pCorner);
        var topOrCorner = Vector128.ConditionalSelect(Vector128.LessThanOrEqual(pTop, pCorner), top, corner);
        return Vector128.ConditionalSelect(takeLeft, left, topOrCorner);
    }

    private static int PaethValue(int top, int left, int corner)
    {
        var base_ = top + left - corner;
        var pLeft = Math.Abs(base_ - left);
        var pTop = Math.Abs(base_ - top);
        var pCorner = Math.Abs(base_ - corner);
        if (pLeft <= pTop && pLeft <= pCorner)
            return left;
        return pTop <= pCorner ? top : corner;
    }

    private static void SmoothValues(int mode, ReadOnlySpan<int> above, ReadOnlySpan<int> left, int n, Span<byte> prediction)
    {
        var weights = Weights.Slice(n, n);
        var bottom = left[n - 1];
        var right = above[n - 1];
        for (var r = 0; r < n; r++)
        {
            for (var c = 0; c < n; c++)
            {
                var vertical = (weights[r] * above[c]) + ((256 - weights[r]) * bottom);
                var horizontal = (weights[c] * left[r]) + ((256 - weights[c]) * right);
                prediction[(r * n) + c] = mode switch
                {
                    Smooth => (byte)((vertical + horizontal + 256) >> 9),
                    SmoothVertical => (byte)((vertical + 128) >> 8),
                    _ => (byte)((horizontal + 128) >> 8),
                };
            }
        }
    }
}
