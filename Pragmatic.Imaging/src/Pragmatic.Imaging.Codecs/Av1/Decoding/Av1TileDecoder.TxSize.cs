// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     A block's transform size: <c>read_tx_size</c> for intra blocks, the transform partition tree of
///     <c>read_tx_size_vartx</c> for intra block copy, and the transform contexts both leave behind.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private const int TxModeSelect = 2;

    private void ReadBlockTxSize()
    {
        var bsize = _mi.BlockSize;
        var above = _aboveTxfm.AsSpan(_miCol);
        var left = _leftTxfm.AsSpan(_miRow & (MaxMib - 1));
        if (_frame.TxMode == TxModeSelect && bsize > Av1Blocks.Block4X4 && !_mi.Skip && _mi.UseIntrabc && !Lossless)
        {
            var maxRect = (int)Av1Blocks.MaxTxRect[bsize];
            var stepHigh = Av1TxSizes.HighUnits(maxRect);
            var stepWide = Av1TxSizes.WideUnits(maxRect);
            for (var idy = 0; idy < _bh; idy += stepHigh)
            for (var idx = 0; idx < _bw; idx += stepWide)
                ReadTxSizeVartx(maxRect, 0, idy, idx);
            return;
        }

        _mi.TxSize = ReadTxSize();
        if (_mi.UseIntrabc)
            _mi.InterTxSize.AsSpan().Fill((byte)_mi.TxSize);
        var skipInter = _mi.Skip && _mi.UseIntrabc;
        above[.._bw].Fill((byte)(skipInter ? _bw * 4 : Av1TxSizes.Wide[_mi.TxSize]));
        left[.._bh].Fill((byte)(skipInter ? _bh * 4 : Av1TxSizes.High[_mi.TxSize]));
    }

    /// <summary><c>read_tx_size</c>.</summary>
    private int ReadTxSize()
    {
        var bsize = _mi.BlockSize;
        if (Lossless)
            return Av1TxSizes.Tx4X4;
        if (bsize == Av1Blocks.Block4X4)
            return Av1Blocks.MaxTxRect[bsize];
        if ((!_mi.UseIntrabc || !_mi.Skip) && _frame.TxMode == TxModeSelect)
        {
            var category = Av1Blocks.TxSizeDepth[bsize] - 1;
            var maxDepth = Av1Blocks.MaxTxDepth[bsize];
            var depth = _reader.Symbol(_cdf.TxSize(category, TxSizeContext()), maxDepth + 1);
            return Av1TxSizes.AtDepth(depth, bsize);
        }

        return Av1TxSizes.FromTxMode(bsize, _frame.TxMode);
    }

    /// <summary><c>get_tx_size_context</c>.</summary>
    private int TxSizeContext()
    {
        var maxRect = Av1Blocks.MaxTxRect[_mi.BlockSize];
        int maxWide = Av1TxSizes.Wide[maxRect], maxHigh = Av1TxSizes.High[maxRect];
        var above = _aboveTxfm[_miCol] >= maxWide;
        var left = _leftTxfm[_miRow & (MaxMib - 1)] >= maxHigh;
        if (_upAvailable && _aboveMi!.UseIntrabc)
            above = Av1Blocks.Wide(_aboveMi.BlockSize) >= maxWide;
        if (_leftAvailable && _leftMi!.UseIntrabc)
            left = Av1Blocks.High(_leftMi.BlockSize) >= maxHigh;
        if (_upAvailable && _leftAvailable)
            return (above ? 1 : 0) + (left ? 1 : 0);
        if (_upAvailable)
            return above ? 1 : 0;
        if (_leftAvailable)
            return left ? 1 : 0;
        return 0;
    }

    /// <summary><c>read_tx_size_vartx</c>: each transform splits at most twice.</summary>
    private void ReadTxSizeVartx(int txSize, int depth, int blkRow, int blkCol)
    {
        var bsize = _mi.BlockSize;
        if (blkRow >= MaxBlockHigh(bsize, 0) || blkCol >= MaxBlockWide(bsize, 0))
            return;
        var smallest = Av1TxSizes.Sub[Av1TxSizes.Sub[Av1Blocks.MaxTxRect[bsize]]];
        var txWideLog2 = Av1TxSizes.WideLog2[smallest] - 2;
        var txHighLog2 = Av1TxSizes.HighLog2[smallest] - 2;
        var strideLog2 = Av1Blocks.MiWideLog2[bsize] - txWideLog2;

        if (depth == 2)
        {
            SetInterTxSize(strideLog2, txWideLog2, txHighLog2, smallest, txSize, txSize, blkRow, blkCol);
            _mi.TxSize = txSize;
            TxfmPartitionUpdate(blkRow, blkCol, txSize, txSize);
            return;
        }

        var context = TxfmPartitionContext(blkRow, blkCol, bsize, txSize);
        if (!_reader.Flag(_cdf.TxfmSplit(context)))
        {
            SetInterTxSize(strideLog2, txWideLog2, txHighLog2, smallest, txSize, txSize, blkRow, blkCol);
            _mi.TxSize = txSize;
            TxfmPartitionUpdate(blkRow, blkCol, txSize, txSize);
            return;
        }

        var sub = (int)Av1TxSizes.Sub[txSize];
        if (sub == Av1TxSizes.Tx4X4)
        {
            SetInterTxSize(strideLog2, txWideLog2, txHighLog2, smallest, txSize, sub, blkRow, blkCol);
            _mi.TxSize = sub;
            TxfmPartitionUpdate(blkRow, blkCol, sub, txSize);
            return;
        }

        for (var row = 0; row < Av1TxSizes.HighUnits(txSize); row += Av1TxSizes.HighUnits(sub))
        for (var col = 0; col < Av1TxSizes.WideUnits(txSize); col += Av1TxSizes.WideUnits(sub))
            ReadTxSizeVartx(sub, depth + 1, blkRow + row, blkCol + col);
    }

    /// <summary><c>set_inter_tx_size</c>.</summary>
    private void SetInterTxSize(
        int strideLog2, int txWideLog2, int txHighLog2, int smallest, int splitSize, int txSize, int blkRow, int blkCol)
    {
        for (var idy = 0; idy < Av1TxSizes.HighUnits(splitSize); idy += Av1TxSizes.HighUnits(smallest))
        for (var idx = 0; idx < Av1TxSizes.WideUnits(splitSize); idx += Av1TxSizes.WideUnits(smallest))
        {
            var index = (((blkRow + idy) >> txHighLog2) << strideLog2) + ((blkCol + idx) >> txWideLog2);
            _mi.InterTxSize[index] = (byte)txSize;
        }
    }

    /// <summary><c>txfm_partition_update</c>: <paramref name="txSize" />'s dimensions over <paramref name="txbSize" />'s span.</summary>
    private void TxfmPartitionUpdate(int blkRow, int blkCol, int txSize, int txbSize)
    {
        var block = Av1TxSizes.ToBlock[txbSize];
        _aboveTxfm.AsSpan(_miCol + blkCol, Av1Blocks.MiWide[block]).Fill(Av1TxSizes.Wide[txSize]);
        _leftTxfm.AsSpan((_miRow & (MaxMib - 1)) + blkRow, Av1Blocks.MiHigh[block]).Fill(Av1TxSizes.High[txSize]);
    }

    /// <summary><c>txfm_partition_context</c>.</summary>
    private int TxfmPartitionContext(int blkRow, int blkCol, int bsize, int txSize)
    {
        var above = _aboveTxfm[_miCol + blkCol] < Av1TxSizes.Wide[txSize] ? 1 : 0;
        var left = _leftTxfm[(_miRow & (MaxMib - 1)) + blkRow] < Av1TxSizes.High[txSize] ? 1 : 0;
        if (txSize == Av1TxSizes.Tx4X4)
            return 0;
        var maxTx = Av1TxSizes.SquareOf(Math.Max(Av1Blocks.Wide(bsize), Av1Blocks.High(bsize)));
        var category = (Av1TxSizes.SquareUp[txSize] != maxTx && maxTx > Av1TxSizes.Tx8X8 ? 1 : 0) + (4 - maxTx) * 2;
        return category * 3 + above + left;
    }

    /// <summary><c>max_block_wide</c>: a plane block's width in 4x4 units, cut at the frame's right edge.</summary>
    private int MaxBlockWide(int planeBsize, int plane)
    {
        var wide = Av1Blocks.Wide(planeBsize);
        if (_mbToRightEdge < 0)
            wide += _mbToRightEdge >> (3 + (plane == 0 ? 0 : _ssx));
        return wide >> 2;
    }

    /// <summary><c>max_block_high</c>.</summary>
    private int MaxBlockHigh(int planeBsize, int plane)
    {
        var high = Av1Blocks.High(planeBsize);
        if (_mbToBottomEdge < 0)
            high += _mbToBottomEdge >> (3 + (plane == 0 ? 0 : _ssy));
        return high >> 2;
    }
}
