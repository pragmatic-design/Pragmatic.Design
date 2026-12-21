// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's <c>BLOCK_SIZE</c> values and the tables of <c>common_data.h</c> indexed by them. A block size is the
///     index libaom gives it: 4X4, 4X8, 8X4, 8X8, 8X16, 16X8, 16X16, 16X32, 32X16, 32X32, 32X64, 64X32, 64X64, 64X128,
///     128X64, 128X128, 4X16, 16X4, 8X32, 32X8, 16X64, 64X16.
/// </summary>
internal static class Av1Blocks
{
    public const int Block4X4 = 0;
    public const int Block8X8 = 3;
    public const int Block16X16 = 6;
    public const int Block64X64 = 12;
    public const int Block128X128 = 15;
    public const int Invalid = 255;

    public const int PartitionNone = 0;
    public const int PartitionHorz = 1;
    public const int PartitionVert = 2;
    public const int PartitionSplit = 3;
    public const int PartitionHorzA = 4;
    public const int PartitionHorzB = 5;
    public const int PartitionVertA = 6;
    public const int PartitionVertB = 7;
    public const int PartitionHorz4 = 8;
    public const int PartitionVert4 = 9;

    public static ReadOnlySpan<byte> MiWideLog2 => [0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 0, 2, 1, 3, 2, 4];
    public static ReadOnlySpan<byte> MiHighLog2 => [0, 1, 0, 1, 2, 1, 2, 3, 2, 3, 4, 3, 4, 5, 4, 5, 2, 0, 3, 1, 4, 2];
    public static ReadOnlySpan<byte> MiWide => [1, 1, 2, 2, 2, 4, 4, 4, 8, 8, 8, 16, 16, 16, 32, 32, 1, 4, 2, 8, 4, 16];
    public static ReadOnlySpan<byte> MiHigh => [1, 2, 1, 2, 4, 2, 4, 8, 4, 8, 16, 8, 16, 32, 16, 32, 4, 1, 8, 2, 16, 4];
    public static ReadOnlySpan<byte> PelsLog2 => [4, 5, 5, 6, 7, 7, 8, 9, 9, 10, 11, 11, 12, 13, 13, 14, 6, 6, 8, 8, 10, 10];

    /// <summary><c>max_txsize_rect_lookup</c>: the largest transform that fits the block.</summary>
    public static ReadOnlySpan<byte> MaxTxRect => [0, 5, 6, 1, 7, 8, 2, 9, 10, 3, 11, 12, 4, 4, 4, 4, 13, 14, 15, 16, 17, 18];

    /// <summary><c>max_txsize_lookup</c>: the largest square transform that fits the block.</summary>
    public static ReadOnlySpan<byte> MaxTxSquare => [0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 4, 0, 0, 1, 1, 2, 2];

    public static ReadOnlySpan<byte> MaxTxDepth => [0, 1, 1, 1, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2, 2];

    /// <summary><c>bsize_to_tx_size_cat</c> plus one.</summary>
    public static ReadOnlySpan<byte> TxSizeDepth => [0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 4, 4, 4, 4, 4, 4, 2, 2, 3, 3, 4, 4];

    /// <summary><c>partition_context_lookup</c>: the above value, then the left one.</summary>
    public static ReadOnlySpan<byte> PartitionContext =>
    [
        31, 31, 31, 30, 30, 31, 30, 30, 30, 28, 28, 30, 28, 28, 28, 24, 24, 28, 24, 24, 24, 16, 16, 24, 16, 16, 16, 0,
        0, 16, 0, 0, 31, 28, 28, 31, 30, 24, 24, 30, 28, 16, 16, 28,
    ];

    /// <summary><c>av1_ss_size_lookup[bsize][ss_x][ss_y]</c>.</summary>
    private static ReadOnlySpan<byte> SubsampledSize =>
    [
        0, 0, 0, 0, 1, 0, Invalid, 0, 2, Invalid, 0, 0, 3, 2, 1, 0, 4, 3, Invalid, 1, 5, Invalid, 3, 2,
        6, 5, 4, 3, 7, 6, Invalid, 4, 8, Invalid, 6, 5, 9, 8, 7, 6, 10, 9, Invalid, 7, 11, Invalid, 9, 8,
        12, 11, 10, 9, 13, 12, Invalid, 10, 14, Invalid, 12, 11, 15, 14, 13, 12, 16, 1, Invalid, 1,
        17, Invalid, 2, 2, 18, 4, Invalid, 16, 19, Invalid, 5, 17, 20, 7, Invalid, 18, 21, Invalid, 8, 19,
    ];

    /// <summary><c>subsize_lookup[partition][square size index]</c>.</summary>
    private static ReadOnlySpan<byte> Subsizes =>
    [
        0, 3, 6, 9, 12, 15,
        Invalid, 2, 5, 8, 11, 14,
        Invalid, 1, 4, 7, 10, 13,
        Invalid, 0, 3, 6, 9, 12,
        Invalid, Invalid, 5, 8, 11, 14,
        Invalid, Invalid, 5, 8, 11, 14,
        Invalid, Invalid, 4, 7, 10, 13,
        Invalid, Invalid, 4, 7, 10, 13,
        Invalid, Invalid, 17, 19, 21, Invalid,
        Invalid, Invalid, 16, 18, 20, Invalid,
    ];

    public static int Wide(int bsize) => MiWide[bsize] * 4;

    public static int High(int bsize) => MiHigh[bsize] * 4;

    /// <summary><c>get_plane_block_size</c>; <see cref="Invalid" /> when the size has no subsampled form.</summary>
    public static int Subsampled(int bsize, int ssx, int ssy) => SubsampledSize[bsize * 4 + ssx * 2 + ssy];

    /// <summary><c>get_partition_subsize</c> of a square block.</summary>
    public static int Subsize(int bsize, int partition)
    {
        var square = bsize switch
        {
            Block4X4 => 0,
            Block8X8 => 1,
            Block16X16 => 2,
            9 => 3,
            Block64X64 => 4,
            _ => 5,
        };
        return Subsizes[partition * 6 + square];
    }
}
