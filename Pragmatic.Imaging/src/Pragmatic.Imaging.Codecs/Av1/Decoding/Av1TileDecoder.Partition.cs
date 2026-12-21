// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The partition tree of a superblock, <c>decode_partition</c>.</summary>
internal sealed partial class Av1TileDecoder
{
    private void DecodePartition(int miRow, int miCol, int bsize)
    {
        if (miRow >= _miRows || miCol >= _miCols)
            return;
        var bw = (int)Av1Blocks.MiWide[bsize];
        var hbs = bw >> 1;
        var quarter = bw / 4;
        var hasRows = miRow + hbs < _miRows;
        var hasCols = miCol + hbs < _miCols;

        if (bsize == _sbSize)
            ReadRestorationUnits(miRow, miCol);

        var partition = bsize < Av1Blocks.Block8X8
            ? Av1Blocks.PartitionNone
            : ReadPartition(miRow, miCol, hasRows, hasCols, bsize);
        var subsize = bsize < Av1Blocks.Block8X8 ? bsize : Av1Blocks.Subsize(bsize, partition);
        if (subsize == Av1Blocks.Invalid)
            throw new ImageDecodeException("An AV1 partition is invalid for its block size.");
        if (Av1Blocks.Subsampled(subsize, _ssx, _ssy) == Av1Blocks.Invalid)
            throw new ImageDecodeException("An AV1 block size is invalid with the stream's chroma subsampling.");
        var bsize2 = bsize < Av1Blocks.Block8X8 ? bsize : Av1Blocks.Subsize(bsize, Av1Blocks.PartitionSplit);

        switch (partition)
        {
            case Av1Blocks.PartitionNone:
                DecodeBlock(miRow, miCol, partition, subsize);
                break;
            case Av1Blocks.PartitionHorz:
                DecodeBlock(miRow, miCol, partition, subsize);
                if (hasRows)
                    DecodeBlock(miRow + hbs, miCol, partition, subsize);
                break;
            case Av1Blocks.PartitionVert:
                DecodeBlock(miRow, miCol, partition, subsize);
                if (hasCols)
                    DecodeBlock(miRow, miCol + hbs, partition, subsize);
                break;
            case Av1Blocks.PartitionSplit:
                DecodePartition(miRow, miCol, subsize);
                DecodePartition(miRow, miCol + hbs, subsize);
                DecodePartition(miRow + hbs, miCol, subsize);
                DecodePartition(miRow + hbs, miCol + hbs, subsize);
                break;
            case Av1Blocks.PartitionHorzA:
                DecodeBlock(miRow, miCol, partition, bsize2);
                DecodeBlock(miRow, miCol + hbs, partition, bsize2);
                DecodeBlock(miRow + hbs, miCol, partition, subsize);
                break;
            case Av1Blocks.PartitionHorzB:
                DecodeBlock(miRow, miCol, partition, subsize);
                DecodeBlock(miRow + hbs, miCol, partition, bsize2);
                DecodeBlock(miRow + hbs, miCol + hbs, partition, bsize2);
                break;
            case Av1Blocks.PartitionVertA:
                DecodeBlock(miRow, miCol, partition, bsize2);
                DecodeBlock(miRow + hbs, miCol, partition, bsize2);
                DecodeBlock(miRow, miCol + hbs, partition, subsize);
                break;
            case Av1Blocks.PartitionVertB:
                DecodeBlock(miRow, miCol, partition, subsize);
                DecodeBlock(miRow, miCol + hbs, partition, bsize2);
                DecodeBlock(miRow + hbs, miCol + hbs, partition, bsize2);
                break;
            case Av1Blocks.PartitionHorz4:
                for (var i = 0; i < 4; i++)
                {
                    var row = miRow + i * quarter;
                    if (i > 0 && row >= _miRows)
                        break;
                    DecodeBlock(row, miCol, partition, subsize);
                }

                break;
            default:
                for (var i = 0; i < 4; i++)
                {
                    var col = miCol + i * quarter;
                    if (i > 0 && col >= _miCols)
                        break;
                    DecodeBlock(miRow, col, partition, subsize);
                }

                break;
        }

        UpdateExtPartitionContext(miRow, miCol, subsize, bsize, partition, bsize2, hbs);
    }

    /// <summary><c>read_partition</c>: at the frame's edge only the partitions that stay inside it can be coded.</summary>
    private int ReadPartition(int miRow, int miCol, bool hasRows, bool hasCols, int bsize)
    {
        if (!hasRows && !hasCols)
            return Av1Blocks.PartitionSplit;
        var bsl = Av1Blocks.MiWideLog2[bsize] - 1;
        var above = (_abovePartition[miCol] >> bsl) & 1;
        var left = (_leftPartition[miRow & (MaxMib - 1)] >> bsl) & 1;
        var cdf = _cdf.Partition(left * 2 + above + bsl * 4);

        if (hasRows && hasCols)
        {
            var symbols = bsize <= Av1Blocks.Block8X8 ? 4 : bsize == Av1Blocks.Block128X128 ? 8 : 10;
            return _reader.Symbol(cdf, symbols);
        }

        Span<ushort> gathered = stackalloc ushort[2];
        int total;
        if (!hasRows)
        {
            total = Probability(cdf, Av1Blocks.PartitionVert) + Probability(cdf, Av1Blocks.PartitionSplit)
                + Probability(cdf, Av1Blocks.PartitionHorzA) + Probability(cdf, Av1Blocks.PartitionVertA)
                + Probability(cdf, Av1Blocks.PartitionVertB);
            if (bsize != Av1Blocks.Block128X128)
                total += Probability(cdf, Av1Blocks.PartitionVert4);
            gathered[0] = (ushort)total;
            return _reader.Decode(gathered, 2) != 0 ? Av1Blocks.PartitionSplit : Av1Blocks.PartitionHorz;
        }

        total = Probability(cdf, Av1Blocks.PartitionHorz) + Probability(cdf, Av1Blocks.PartitionSplit)
            + Probability(cdf, Av1Blocks.PartitionHorzA) + Probability(cdf, Av1Blocks.PartitionHorzB)
            + Probability(cdf, Av1Blocks.PartitionVertA);
        if (bsize != Av1Blocks.Block128X128)
            total += Probability(cdf, Av1Blocks.PartitionHorz4);
        gathered[0] = (ushort)total;
        return _reader.Decode(gathered, 2) != 0 ? Av1Blocks.PartitionSplit : Av1Blocks.PartitionVert;
    }

    /// <summary><c>cdf_element_prob</c> on an inverse CDF.</summary>
    private static int Probability(ReadOnlySpan<ushort> icdf, int element) =>
        (element > 0 ? icdf[element - 1] : 32768) - icdf[element];

    /// <summary><c>update_ext_partition_context</c>.</summary>
    private void UpdateExtPartitionContext(int miRow, int miCol, int subsize, int bsize, int partition, int bsize2, int hbs)
    {
        if (bsize < Av1Blocks.Block8X8)
            return;
        switch (partition)
        {
            case Av1Blocks.PartitionSplit when bsize != Av1Blocks.Block8X8:
                break;
            case Av1Blocks.PartitionHorzA:
                UpdatePartitionContext(miRow, miCol, bsize2, subsize);
                UpdatePartitionContext(miRow + hbs, miCol, subsize, subsize);
                break;
            case Av1Blocks.PartitionHorzB:
                UpdatePartitionContext(miRow, miCol, subsize, subsize);
                UpdatePartitionContext(miRow + hbs, miCol, bsize2, subsize);
                break;
            case Av1Blocks.PartitionVertA:
                UpdatePartitionContext(miRow, miCol, bsize2, subsize);
                UpdatePartitionContext(miRow, miCol + hbs, subsize, subsize);
                break;
            case Av1Blocks.PartitionVertB:
                UpdatePartitionContext(miRow, miCol, subsize, subsize);
                UpdatePartitionContext(miRow, miCol + hbs, bsize2, subsize);
                break;
            default:
                UpdatePartitionContext(miRow, miCol, subsize, bsize);
                break;
        }
    }

    /// <summary><c>update_partition_context</c>: <paramref name="subsize" />'s context over <paramref name="bsize" />'s span.</summary>
    private void UpdatePartitionContext(int miRow, int miCol, int subsize, int bsize)
    {
        _abovePartition.AsSpan(miCol, Av1Blocks.MiWide[bsize]).Fill(Av1Blocks.PartitionContext[subsize * 2]);
        _leftPartition.AsSpan(miRow & (MaxMib - 1), Av1Blocks.MiHigh[bsize]).Fill(Av1Blocks.PartitionContext[subsize * 2 + 1]);
    }
}
