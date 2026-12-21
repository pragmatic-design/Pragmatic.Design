// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's <c>TX_SIZE</c> values and the transform tables of <c>common_data.h</c> and <c>blockd.h</c>. A transform
///     size is the index libaom gives it: 4X4, 8X8, 16X16, 32X32, 64X64, 4X8, 8X4, 8X16, 16X8, 16X32, 32X16, 32X64, 64X32,
///     4X16, 16X4, 8X32, 32X8, 16X64, 64X16.
/// </summary>
internal static class Av1TxSizes
{
    public const int Tx4X4 = 0;
    public const int Tx8X8 = 1;
    public const int Tx16X16 = 2;
    public const int Tx32X32 = 3;
    public const int Tx64X64 = 4;

    public static ReadOnlySpan<byte> Wide => [4, 8, 16, 32, 64, 4, 8, 8, 16, 16, 32, 32, 64, 4, 16, 8, 32, 16, 64];
    public static ReadOnlySpan<byte> High => [4, 8, 16, 32, 64, 8, 4, 16, 8, 32, 16, 64, 32, 16, 4, 32, 8, 64, 16];
    public static ReadOnlySpan<byte> WideLog2 => [2, 3, 4, 5, 6, 2, 3, 3, 4, 4, 5, 5, 6, 2, 4, 3, 5, 4, 6];
    public static ReadOnlySpan<byte> HighLog2 => [2, 3, 4, 5, 6, 3, 2, 4, 3, 5, 4, 6, 5, 4, 2, 5, 3, 6, 4];

    /// <summary><c>sub_tx_size_map</c>: the transform a split produces.</summary>
    public static ReadOnlySpan<byte> Sub => [0, 0, 1, 2, 3, 0, 0, 1, 1, 2, 2, 3, 3, 5, 6, 7, 8, 9, 10];

    /// <summary><c>txsize_sqr_map</c>: the square of the smaller side.</summary>
    public static ReadOnlySpan<byte> Square => [0, 1, 2, 3, 4, 0, 0, 1, 1, 2, 2, 3, 3, 0, 0, 1, 1, 2, 2];

    /// <summary><c>txsize_sqr_up_map</c>: the square of the larger side.</summary>
    public static ReadOnlySpan<byte> SquareUp => [0, 1, 2, 3, 4, 1, 1, 2, 2, 3, 3, 4, 4, 2, 2, 3, 3, 4, 4];

    public static ReadOnlySpan<byte> Log2Minus4 => [0, 2, 4, 6, 6, 1, 1, 3, 3, 5, 5, 6, 6, 2, 2, 4, 4, 5, 5];

    /// <summary><c>txsize_to_bsize</c>: the block of the transform's dimensions.</summary>
    public static ReadOnlySpan<byte> ToBlock => [0, 3, 6, 9, 12, 1, 2, 4, 5, 7, 8, 10, 11, 16, 17, 18, 19, 20, 21];

    public static int WideUnits(int txSize) => Wide[txSize] >> 2;

    public static int HighUnits(int txSize) => High[txSize] >> 2;

    /// <summary><c>av1_get_adjusted_tx_size</c>: 64-point dimensions code only their first 32 coefficients.</summary>
    public static int Adjusted(int txSize) => txSize switch
    {
        4 or 11 or 12 => Tx32X32,
        18 => 10,
        17 => 9,
        _ => txSize,
    };

    /// <summary><c>get_txsize_entropy_ctx</c>.</summary>
    public static int EntropyContext(int txSize) => (Square[txSize] + SquareUp[txSize] + 1) >> 1;

    /// <summary>The square transform whose side is <paramref name="pixels" />, libaom's <c>get_sqr_tx_size</c>.</summary>
    public static int SquareOf(int pixels) => pixels switch
    {
        128 or 64 => Tx64X64,
        32 => Tx32X32,
        16 => Tx16X16,
        8 => Tx8X8,
        _ => Tx4X4,
    };

    /// <summary><c>av1_get_max_uv_txsize</c>.</summary>
    public static int MaxChroma(int blockSize, int ssx, int ssy) =>
        Adjusted(Av1Blocks.MaxTxRect[Av1Blocks.Subsampled(blockSize, ssx, ssy)]);

    /// <summary><c>tx_size_from_tx_mode</c>: <paramref name="txMode" /> 0 is ONLY_4X4, otherwise the largest is 64x64.</summary>
    public static int FromTxMode(int blockSize, int txMode)
    {
        var largest = txMode == 0 ? Tx4X4 : Tx64X64;
        var rect = Av1Blocks.MaxTxRect[blockSize];
        if (blockSize == Av1Blocks.Block4X4)
            return Math.Min(Av1Blocks.MaxTxSquare[blockSize], largest);
        return Square[rect] <= largest ? rect : largest;
    }

    /// <summary><c>depth_to_tx_size</c>.</summary>
    public static int AtDepth(int depth, int blockSize)
    {
        var txSize = (int)Av1Blocks.MaxTxRect[blockSize];
        for (var d = 0; d < depth; d++)
            txSize = Sub[txSize];
        return txSize;
    }
}
