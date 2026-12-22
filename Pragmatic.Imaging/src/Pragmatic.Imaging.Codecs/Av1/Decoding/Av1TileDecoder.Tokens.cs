// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The walk over a block's transform blocks, <c>decode_token_recon_block</c>: by 64x64 unit, then by plane, then by
///     transform. Intra block copy follows each luma transform's place in the partition tree.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    /// <summary><c>av1_get_txb_size_index</c>'s tables, by block size.</summary>
    private static ReadOnlySpan<byte> TxbWideLog2 => [0, 0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 3, 3, 0, 1, 1, 2, 2, 3];

    private static ReadOnlySpan<byte> TxbHighLog2 => [0, 0, 0, 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 3, 3, 1, 0, 2, 1, 3, 2];
    private static ReadOnlySpan<byte> TxbStrideLog2 => [0, 0, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 1, 1, 2, 2, 0, 1, 0, 1, 0, 1];

    private void DecodeTokens()
    {
        if (_mi.UseIntrabc && _picture is not null)
            PredictCopy();
        if (_mi.UseIntrabc && _mi.Skip)
        {
            StoreCflAfterCopy();
            return;
        }

        var bsize = _mi.BlockSize;
        var maxWide = MaxBlockWide(bsize, 0);
        var maxHigh = MaxBlockHigh(bsize, 0);
        var unitWide = Math.Min(maxWide, 16);
        var unitHigh = Math.Min(maxHigh, 16);

        for (var row = 0; row < maxHigh; row += unitHigh)
        for (var col = 0; col < maxWide; col += unitWide)
        for (var plane = 0; plane < _planes; plane++)
        {
            if (plane > 0 && !_chromaRef)
                break;
            var ssx = plane == 0 ? 0 : _ssx;
            var ssy = plane == 0 ? 0 : _ssy;
            var unitHeight = (Math.Min(unitHigh + row, maxHigh) + ((1 << ssy) >> 1)) >> ssy;
            var unitWidth = (Math.Min(unitWide + col, maxWide) + ((1 << ssx) >> 1)) >> ssx;

            if (!_mi.UseIntrabc)
            {
                var txSize = Lossless ? Av1TxSizes.Tx4X4 : plane == 0 ? _mi.TxSize : Av1TxSizes.MaxChroma(bsize, ssx, ssy);
                for (var blkRow = row >> ssy; blkRow < unitHeight; blkRow += Av1TxSizes.HighUnits(txSize))
                for (var blkCol = col >> ssx; blkCol < unitWidth; blkCol += Av1TxSizes.WideUnits(txSize))
                {
                    var txType = _mi.Skip ? Av1TxTypes.DctDct : ReadCoefficients(plane, blkRow, blkCol, txSize);
                    if (_picture is not null)
                        ReconstructIntra(plane, blkRow, blkCol, txSize, txType);
                }

                continue;
            }

            var planeBsize = Av1Blocks.Subsampled(bsize, ssx, ssy);
            var maxTx = Lossless ? Av1TxSizes.Tx4X4
                : plane == 0 ? Av1Blocks.MaxTxRect[planeBsize]
                : Av1TxSizes.Adjusted(Av1Blocks.MaxTxRect[planeBsize]);
            for (var blkRow = row >> ssy; blkRow < unitHeight; blkRow += Av1TxSizes.HighUnits(maxTx))
            for (var blkCol = col >> ssx; blkCol < unitWidth; blkCol += Av1TxSizes.WideUnits(maxTx))
                DecodeReconstructTx(plane, planeBsize, blkRow, blkCol, maxTx);
        }

        if (_mi.UseIntrabc)
            StoreCflAfterCopy();
    }

    /// <summary><c>decode_reconstruct_tx</c>: luma descends the partition tree to the size the block coded.</summary>
    private void DecodeReconstructTx(int plane, int planeBsize, int blkRow, int blkCol, int txSize)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        var planeTx = plane > 0
            ? Av1TxSizes.MaxChroma(_mi.BlockSize, ssx, ssy)
            : _mi.InterTxSize[TxbSizeIndex(planeBsize, blkRow, blkCol)];
        var maxHigh = MaxBlockHigh(planeBsize, plane);
        var maxWide = MaxBlockWide(planeBsize, plane);
        if (blkRow >= maxHigh || blkCol >= maxWide)
            return;
        if (txSize == planeTx || plane > 0)
        {
            var txType = ReadCoefficients(plane, blkRow, blkCol, txSize);
            if (_picture is not null)
                AddResidual(plane, blkRow, blkCol, txSize, txType);
            return;
        }

        var sub = (int)Av1TxSizes.Sub[txSize];
        var rowEnd = Math.Min(Av1TxSizes.HighUnits(txSize), maxHigh - blkRow);
        var colEnd = Math.Min(Av1TxSizes.WideUnits(txSize), maxWide - blkCol);
        for (var row = 0; row < rowEnd; row += Av1TxSizes.HighUnits(sub))
        for (var col = 0; col < colEnd; col += Av1TxSizes.WideUnits(sub))
            DecodeReconstructTx(plane, planeBsize, blkRow + row, blkCol + col, sub);
    }

    private static int TxbSizeIndex(int bsize, int blkRow, int blkCol) =>
        ((blkRow >> TxbHighLog2[bsize]) << TxbStrideLog2[bsize]) + (blkCol >> TxbWideLog2[bsize]);

    /// <summary><c>av1_read_coeffs_txb_facade</c>: the coefficients, then the contexts they leave. Returns the transform type.</summary>
    private int ReadCoefficients(int plane, int blkRow, int blkCol, int txSize)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        var planeBsize = Av1Blocks.Subsampled(_mi.BlockSize, ssx, ssy);
        var above = _aboveEntropy[plane].AsSpan(_aboveContext[plane] + blkCol, Av1TxSizes.WideUnits(txSize));
        var left = _leftEntropy[plane].AsSpan(_leftContext[plane] + blkRow, Av1TxSizes.HighUnits(txSize));
        var (skipContext, dcSignContext) = TxbContext(planeBsize, txSize, plane, above, left);
        var culLevel = ReadCoeffsTxb(plane, blkRow, blkCol, txSize, skipContext, dcSignContext, out var txType);

        var aboveCount = above.Length;
        if (culLevel != 0 && _mbToRightEdge < 0)
            aboveCount = Math.Max(0, Math.Min(aboveCount, MaxBlockWide(planeBsize, plane) - blkCol));
        above[..aboveCount].Fill((byte)culLevel);
        above[aboveCount..].Clear();
        var leftCount = left.Length;
        if (culLevel != 0 && _mbToBottomEdge < 0)
            leftCount = Math.Max(0, Math.Min(leftCount, MaxBlockHigh(planeBsize, plane) - blkRow));
        left[..leftCount].Fill((byte)culLevel);
        left[leftCount..].Clear();

        if (!_mi.UseIntrabc || plane != 0)
            return txType;
        var txWide = Av1TxSizes.WideUnits(txSize);
        var txHigh = Av1TxSizes.HighUnits(txSize);
        if (txWide != 16 && txHigh != 16)
            return txType;
        for (var idy = 0; idy < txHigh; idy += 4)
        for (var idx = 0; idx < txWide; idx += 4)
            _txTypeMap[(_miRow + blkRow + idy) * _txTypeStride + _miCol + blkCol + idx] = (byte)txType;
        return txType;
    }

    /// <summary><c>get_txb_ctx</c>: the skip context, and the DC sign context from the neighbours' DC signs.</summary>
    private static (int Skip, int DcSign) TxbContext(
        int planeBsize, int txSize, int plane, ReadOnlySpan<byte> above, ReadOnlySpan<byte> left)
    {
        var dcSign = 0;
        foreach (var a in above)
            dcSign += (a >> 3) switch { 1 => -1, 2 => 1, _ => 0 };
        foreach (var l in left)
            dcSign += (l >> 3) switch { 1 => -1, 2 => 1, _ => 0 };
        var dcSignContext = dcSign < 0 ? 1 : dcSign > 0 ? 2 : 0;

        if (plane == 0)
        {
            if (planeBsize == Av1TxSizes.ToBlock[txSize])
                return (0, dcSignContext);
            int top = 0, side = 0;
            foreach (var a in above)
                top |= a;
            foreach (var l in left)
                side |= l;
            top = Math.Min(top & 7, 4);
            side = Math.Min(side & 7, 4);
            return (SkipContexts[top * 5 + side], dcSignContext);
        }

        var any = (above.ContainsAnyExcept((byte)0) ? 1 : 0) + (left.ContainsAnyExcept((byte)0) ? 1 : 0);
        var offset = Av1Blocks.PelsLog2[planeBsize] > Av1Blocks.PelsLog2[Av1TxSizes.ToBlock[txSize]] ? 10 : 7;
        return (any + offset, dcSignContext);
    }

    private static ReadOnlySpan<byte> SkipContexts =>
        [1, 2, 2, 2, 3, 2, 4, 4, 4, 5, 2, 4, 4, 4, 5, 2, 4, 4, 4, 5, 3, 5, 5, 5, 6];
}
