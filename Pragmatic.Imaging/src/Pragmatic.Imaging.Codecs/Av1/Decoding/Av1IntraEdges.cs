// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The edge of decoded pixels intra prediction reads from, as <c>reconintra.c</c> prepares it: whether the pixels past
///     the top right and the bottom left are decoded yet, and the smoothing and upsampling of the edge before a
///     directional prediction.
/// </summary>
internal static partial class Av1IntraEdges
{
    private const int MaxMibSizeLog2 = 5;

    /// <summary><c>has_top_right</c>.</summary>
    public static bool HasTopRight(
        int sbSize, int bsize, int miRow, int miCol, bool topAvailable, bool rightAvailable, int partition, int txSize,
        int rowOff, int colOff, int ssx, int ssy)
    {
        if (!topAvailable || !rightAvailable)
            return false;
        var planeBwUnit = Math.Max(Av1Blocks.MiWide[bsize] >> ssx, 1);
        var topRightCount = Av1TxSizes.WideUnits(txSize);

        if (rowOff > 0)
        {
            if (Av1Blocks.Wide(bsize) > 64)
            {
                if (rowOff == 16 >> ssy && colOff + topRightCount == 16 >> ssx)
                    return true;
                var planeBwUnit64 = 16 >> ssx;
                return colOff % planeBwUnit64 + topRightCount < planeBwUnit64;
            }

            return colOff + topRightCount < planeBwUnit;
        }

        if (colOff + topRightCount < planeBwUnit)
            return true;
        int bwLog2 = Av1Blocks.MiWideLog2[bsize], bhLog2 = Av1Blocks.MiHighLog2[bsize];
        int sbMi = Av1Blocks.MiHigh[sbSize];
        var rowInSb = (miRow & (sbMi - 1)) >> bhLog2;
        var colInSb = (miCol & (sbMi - 1)) >> bwLog2;
        if (rowInSb == 0)
            return true;
        if (((colInSb + 1) << bwLog2) >= sbMi)
            return false;
        var index = (rowInSb << (MaxMibSizeLog2 - bwLog2)) + colInSb;
        var vertical = partition is Av1Blocks.PartitionVertA or Av1Blocks.PartitionVertB;
        var table = vertical ? TopRightVertical : TopRight;
        var start = vertical ? TopRightVerticalStart[bsize] : TopRightStart[bsize];
        return ((table[start + index / 8] >> (index % 8)) & 1) != 0;
    }

    /// <summary><c>has_bottom_left</c>.</summary>
    public static bool HasBottomLeft(
        int sbSize, int bsize, int miRow, int miCol, bool bottomAvailable, bool leftAvailable, int partition, int txSize,
        int rowOff, int colOff, int ssx, int ssy)
    {
        if (!bottomAvailable || !leftAvailable)
            return false;
        var bottomLeftCount = Av1TxSizes.HighUnits(txSize);
        if (Av1Blocks.Wide(bsize) > 64 && colOff > 0)
        {
            var planeBwUnit64 = 16 >> ssx;
            if (colOff % planeBwUnit64 == 0)
            {
                var planeBhUnit64 = 16 >> ssy;
                var planeBh = Math.Min(Av1Blocks.MiHigh[bsize] >> ssy, planeBhUnit64);
                return rowOff % planeBhUnit64 + bottomLeftCount < planeBh;
            }
        }

        if (colOff > 0)
            return false;
        var planeBhUnit = Math.Max(Av1Blocks.MiHigh[bsize] >> ssy, 1);
        if (rowOff + bottomLeftCount < planeBhUnit)
            return true;
        int bwLog2 = Av1Blocks.MiWideLog2[bsize], bhLog2 = Av1Blocks.MiHighLog2[bsize];
        int sbMi = Av1Blocks.MiHigh[sbSize];
        var rowInSb = (miRow & (sbMi - 1)) >> bhLog2;
        var colInSb = (miCol & (sbMi - 1)) >> bwLog2;
        if (colInSb == 0)
        {
            var rowOffInSb = ((rowInSb << bhLog2) >> ssy) + rowOff;
            return rowOffInSb + bottomLeftCount < sbMi >> ssy;
        }

        if (((rowInSb + 1) << bhLog2) >= sbMi)
            return false;
        var index = (rowInSb << (MaxMibSizeLog2 - bwLog2)) + colInSb;
        var vertical = partition is Av1Blocks.PartitionVertA or Av1Blocks.PartitionVertB;
        var table = vertical ? BottomLeftVertical : BottomLeft;
        var start = vertical ? BottomLeftVerticalStart[bsize] : BottomLeftStart[bsize];
        return ((table[start + index / 8] >> (index % 8)) & 1) != 0;
    }

    /// <summary><c>scale_chroma_bsize</c>: a subsampled block smaller than 8 predicts at the size of the luma it covers.</summary>
    public static int ScaleChromaBlock(int bsize, int ssx, int ssy) => bsize switch
    {
        0 => ssx == 1 && ssy == 1 ? 3 : ssx == 1 ? 2 : ssy == 1 ? 1 : 0,
        1 => ssx == 1 ? 3 : 1,
        2 => ssy == 1 ? 3 : 2,
        16 => ssx == 1 ? 4 : 16,
        17 => ssy == 1 ? 5 : 17,
        _ => bsize,
    };

    /// <summary><c>intra_edge_filter_strength</c>; <paramref name="smooth" /> is <c>get_intra_edge_filter_type</c>.</summary>
    public static int FilterStrength(int bs0, int bs1, int delta, bool smooth)
    {
        var d = Math.Abs(delta);
        var wh = bs0 + bs1;
        if (!smooth)
        {
            if (wh <= 8)
                return d >= 56 ? 1 : 0;
            if (wh <= 16)
                return d >= 40 ? 1 : 0;
            if (wh <= 24)
                return d >= 32 ? 3 : d >= 16 ? 2 : d >= 8 ? 1 : 0;
            if (wh <= 32)
                return d >= 32 ? 3 : d >= 4 ? 2 : d >= 1 ? 1 : 0;
            return d >= 1 ? 3 : 0;
        }

        if (wh <= 8)
            return d >= 64 ? 2 : d >= 40 ? 1 : 0;
        if (wh <= 16)
            return d >= 48 ? 2 : d >= 20 ? 1 : 0;
        if (wh <= 24)
            return d >= 4 ? 3 : 0;
        return d >= 1 ? 3 : 0;
    }

    /// <summary><c>av1_use_intra_edge_upsample</c>.</summary>
    public static bool UseUpsample(int bs0, int bs1, int delta, bool smooth)
    {
        var d = Math.Abs(delta);
        if (d == 0 || d >= 40)
            return false;
        return smooth ? bs0 + bs1 <= 8 : bs0 + bs1 <= 16;
    }

    /// <summary><c>av1_filter_intra_edge_c</c> over <paramref name="edge" />, its first sample left as it is.</summary>
    public static void FilterEdge(Span<byte> edge, int strength)
    {
        if (strength == 0)
            return;
        ReadOnlySpan<byte> kernel = strength switch
        {
            1 => [0, 4, 8, 4, 0],
            2 => [0, 5, 6, 5, 0],
            _ => [2, 4, 4, 4, 2],
        };
        Span<byte> copy = stackalloc byte[edge.Length];
        edge.CopyTo(copy);
        var last = edge.Length - 1;
        for (var i = 1; i < edge.Length; i++)
        {
            var s = 0;
            for (var j = 0; j < 5; j++)
                s += copy[Math.Clamp(i - 2 + j, 0, last)] * kernel[j];
            edge[i] = (byte)((s + 8) >> 4);
        }
    }

    /// <summary><c>av1_upsample_intra_edge_c</c>: <paramref name="size" /> samples from <paramref name="start" /> become twice as many, written from <c>start - 2</c>.</summary>
    public static void Upsample(Span<byte> buffer, int start, int size)
    {
        Span<byte> source = stackalloc byte[size + 3];
        source[0] = buffer[start - 1];
        source[1] = buffer[start - 1];
        for (var i = 0; i < size; i++)
            source[i + 2] = buffer[start + i];
        source[size + 2] = buffer[start + size - 1];

        buffer[start - 2] = source[0];
        for (var i = 0; i < size; i++)
        {
            var s = -source[i] + 9 * source[i + 1] + 9 * source[i + 2] - source[i + 3];
            buffer[start + 2 * i - 1] = (byte)Math.Clamp((s + 8) >> 4, 0, 255);
            buffer[start + 2 * i] = source[i + 2];
        }
    }
}
