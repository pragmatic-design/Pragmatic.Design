namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The intra predictions of AV1 (7.11.2) the encoder chooses from, for a square block of 4 to 32 samples, read from the
///     reconstruction around it as the decoder reads it. The edge filter is off in the sequence header, so a directional
///     prediction reads the edges as they are. Only the angles strictly between 90 and 180 degrees are predicted besides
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

    // Dr_Intra_Derivative, by angle.
    private static int Derivative(int angle) => angle switch
    {
        3 => 1023, 6 => 547, 9 => 372, 14 => 273, 17 => 215, 20 => 178, 23 => 151, 26 => 132, 29 => 116, 32 => 102,
        36 => 90, 39 => 80, 42 => 71, 45 => 64, 48 => 57, 51 => 51, 54 => 45, 58 => 40, 61 => 35, 64 => 31, 67 => 27,
        70 => 23, 73 => 19, 76 => 15, 81 => 11, 84 => 7, 87 => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(angle)),
    };

    /// <summary>A prediction: a mode and, for a directional one, its angle delta in the three bits above it.</summary>
    public static int With(int mode, int angleDelta) => mode | ((angleDelta & 7) << 4);

    /// <summary>The intra mode of a prediction.</summary>
    public static int ModeOf(int prediction) => prediction & 15;

    /// <summary>The angle delta of a prediction, -3 to 3.</summary>
    public static int AngleDeltaOf(int prediction) => (((prediction >> 4) & 7) ^ 4) - 4;

    /// <summary>Whether a mode codes an angle delta.</summary>
    public static bool IsDirectional(int mode) => mode is >= Vertical and < Smooth;

    /// <summary>
    ///     The prediction <paramref name="predictionId" /> (<see cref="With" />) for the <paramref name="n" />-square block at
    ///     (<paramref name="x" />, <paramref name="y" />), 4 to 32 samples, row-major into <paramref name="prediction" />.
    /// </summary>
    public static void Predict(
        int predictionId, ReadOnlySpan<byte> plane, int stride, int x, int y, int n, bool haveAbove, bool haveLeft,
        Span<byte> prediction)
    {
        var mode = ModeOf(predictionId);
        Span<int> above = stackalloc int[MostSamples];
        Span<int> left = stackalloc int[MostSamples];
        for (var i = 0; i < n; i++)
        {
            above[i] = haveAbove ? plane[((y - 1) * stride) + x + i] : haveLeft ? plane[(y * stride) + x - 1] : 127;
            left[i] = haveLeft ? plane[((y + i) * stride) + x - 1] : haveAbove ? plane[((y - 1) * stride) + x] : 129;
        }

        var corner = haveAbove && haveLeft ? plane[((y - 1) * stride) + x - 1]
            : haveAbove ? plane[((y - 1) * stride) + x]
            : haveLeft ? plane[(y * stride) + x - 1]
            : 128;

        var angle = IsDirectional(mode) ? BaseAngle[mode] + (3 * AngleDeltaOf(predictionId)) : 0;
        if (angle is > 90 and < 180)
        {
            Directional(angle, above, left, corner, n, prediction);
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
                {
                    for (var c = 0; c < n; c++)
                        prediction[(r * n) + c] = (byte)PaethValue(above[c], left[r], corner);
                }

                break;
            default:
                SmoothValues(mode, above, left, n, prediction);
                break;
        }
    }

    // 7.11.2.4 for 90 < pAngle < 180 with no upsampling: each sample interpolated between two of the row above, or of
    // the column to the left where the ray leaves the block through it; the corner is index -1 of both.
    private static void Directional(
        int angle, ReadOnlySpan<int> above, ReadOnlySpan<int> left, int corner, int n, Span<byte> prediction)
    {
        Span<int> aboveRow = stackalloc int[MostSamples + 1];
        Span<int> leftCol = stackalloc int[MostSamples + 1];
        aboveRow[0] = corner;
        leftCol[0] = corner;
        above[..n].CopyTo(aboveRow[1..]);
        left[..n].CopyTo(leftCol[1..]);
        var dx = Derivative(180 - angle);
        var dy = Derivative(angle - 90);
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                var idx = (j << 6) - ((i + 1) * dx);
                var edge = aboveRow;
                if (idx >> 6 < -1)
                {
                    idx = (i << 6) - ((j + 1) * dy);
                    edge = leftCol;
                }

                var at = (idx >> 6) + 1;
                var shift = (idx >> 1) & 0x1F;
                prediction[(i * n) + j] = (byte)(((edge[at] * (32 - shift)) + (edge[at + 1] * shift) + 16) >> 5);
            }
        }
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
