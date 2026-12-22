// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The intra prediction of one transform block into the frame, <c>av1_predict_intra_block_facade</c>: the neighbours it
///     may read, the edges built from them, and the predictor its mode names.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private readonly byte[] _aboveEdge = new byte[Av1IntraPredictor.EdgeLength];
    private readonly byte[] _leftEdge = new byte[Av1IntraPredictor.EdgeLength];

    /// <summary>Where the block's samples of <paramref name="plane" /> start: a chroma block of a 4-wide or high luma block starts at the even one.</summary>
    private int PlaneOrigin(int plane)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        var miRow = ssy != 0 && (_miRow & 1) != 0 && _bh == 1 ? _miRow - 1 : _miRow;
        var miCol = ssx != 0 && (_miCol & 1) != 0 && _bw == 1 ? _miCol - 1 : _miCol;
        return ((miRow * 4) >> ssy) * _picture!.Stride[plane] + ((miCol * 4) >> ssx);
    }

    private void PredictIntra(int plane, int blkRow, int blkCol, int txSize)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        var stride = _picture!.Stride[plane];
        int x = blkCol << 2, y = blkRow << 2;
        var at = PlaneOrigin(plane) + y * stride + x;
        var samples = _picture.Samples[plane];
        var dst = samples.AsSpan(at);
        int txw = Av1TxSizes.Wide[txSize], txh = Av1TxSizes.High[txSize];
        var wpx = Math.Max(4, (_bw * 4) >> ssx);
        var hpx = Math.Max(4, (_bh * 4) >> ssy);

        var paletteSize = plane == 0 ? _mi.PaletteSizeY : _mi.PaletteSizeUv;
        if (paletteSize > 0)
        {
            var map = _colorMap[plane == 0 ? 0 : 1];
            var colors = _mi.PaletteColors.AsSpan(plane * PaletteMaxSize, PaletteMaxSize);
            for (var r = 0; r < txh; r++)
            for (var c = 0; c < txw; c++)
                dst[r * stride + c] = (byte)colors[map[(r + y) * wpx + c + x]];
            return;
        }

        var mode = plane == 0 ? _mi.Mode : _mi.UvAsYMode;
        var filterIntra = plane == 0 && _mi.UseFilterIntra;
        var haveTop = blkRow != 0 || (ssy != 0 ? _chromaUpAvailable : _upAvailable);
        var haveLeft = blkCol != 0 || (ssx != 0 ? _chromaLeftAvailable : _leftAvailable);
        var xr = (_mbToRightEdge >> (3 + ssx)) + wpx - x - txw;
        var yd = (_mbToBottomEdge >> (3 + ssy)) + hpx - y - txh;
        var nTop = haveTop ? Math.Min(txw, xr + txw) : 0;
        var nLeft = haveLeft ? Math.Min(txh, yd + txh) : 0;
        var directional = mode is >= Av1IntraPredictor.VPred and <= Av1IntraPredictor.D67Pred;

        if (!filterIntra && !directional)
            PredictNonDirectional(samples, at, stride, dst, mode, txw, txh, nTop, nLeft);
        else
            PredictDirectionalOrFilter(plane, blkRow, blkCol, txSize, samples, at, stride, dst, mode, filterIntra, haveTop, haveLeft, xr, yd, nTop, nLeft);

        if (plane > 0 && _mi.UvMode == Av1ModeInfo.UvCfl)
            _cfl!.Predict(dst, stride, txSize, _mi.CflAlphaIndex, _mi.CflAlphaSigns, plane);
    }

    /// <summary><c>build_non_directional_intra_predictors</c>: every one of these modes reads both edges.</summary>
    private void PredictNonDirectional(byte[] samples, int at, int stride, Span<byte> dst, int mode, int txw, int txh, int nTop, int nLeft)
    {
        var above = _aboveEdge.AsSpan();
        var left = _leftEdge.AsSpan();
        const int origin = Av1IntraPredictor.Origin;
        left.Fill(129);
        if (nLeft > 0)
        {
            for (var i = 0; i < nLeft; i++)
                left[origin + i] = samples[at + i * stride - 1];
            left.Slice(origin + nLeft, txh - nLeft).Fill(left[origin + nLeft - 1]);
        }
        else if (nTop > 0)
        {
            left.Slice(origin, txh).Fill(samples[at - stride]);
        }

        above.Fill(127);
        if (nTop > 0)
        {
            samples.AsSpan(at - stride, nTop).CopyTo(above[origin..]);
            above.Slice(origin + nTop, txw - nTop).Fill(above[origin + nTop - 1]);
        }
        else if (nLeft > 0)
        {
            above.Slice(origin, txw).Fill(samples[at - 1]);
        }

        SetCorner(samples, at, stride, nTop, nLeft);
        switch (mode)
        {
            case Av1IntraPredictor.DcPred:
                Av1IntraPredictor.Dc(dst, stride, txw, txh, above, left, nLeft > 0, nTop > 0);
                break;
            case Av1IntraPredictor.PaethPred:
                Av1IntraPredictor.Paeth(dst, stride, txw, txh, above, left);
                break;
            default:
                Av1IntraPredictor.Smooth(mode, dst, stride, txw, txh, above, left);
                break;
        }
    }

    private void SetCorner(byte[] samples, int at, int stride, int nTop, int nLeft)
    {
        const int origin = Av1IntraPredictor.Origin;
        _aboveEdge[origin - 1] = nTop > 0 && nLeft > 0 ? samples[at - stride - 1]
            : nTop > 0 ? samples[at - stride]
            : nLeft > 0 ? samples[at - 1]
            : (byte)128;
        _leftEdge[origin - 1] = _aboveEdge[origin - 1];
    }

    /// <summary>
    ///     <c>av1_predict_intra_block</c>'s second half and <c>build_directional_and_filter_intra_predictors</c>: the edges
    ///     reach past the block where the angle needs it and the pixels are decoded, and are smoothed or upsampled first.
    /// </summary>
    private void PredictDirectionalOrFilter(
        int plane, int blkRow, int blkCol, int txSize, byte[] samples, int at, int stride, Span<byte> dst, int mode,
        bool filterIntra, bool haveTop, bool haveLeft, int xr, int yd, int nTop, int nLeft)
    {
        var ssx = plane == 0 ? 0 : _ssx;
        var ssy = plane == 0 ? 0 : _ssy;
        int txw = Av1TxSizes.Wide[txSize], txh = Av1TxSizes.High[txSize];
        var rightAvailable = _miCol + ((blkCol + Av1TxSizes.WideUnits(txSize)) << ssx) < _tileColEnd;
        var bottomAvailable = yd > 0 && _miRow + ((blkRow + Av1TxSizes.HighUnits(txSize)) << ssy) < _tileRowEnd;
        var bsize = ssx != 0 || ssy != 0 ? Av1IntraEdges.ScaleChromaBlock(_mi.BlockSize, ssx, ssy) : _mi.BlockSize;

        var angle = 0;
        bool needTopRight = false, needBottomLeft = false;
        if (!filterIntra)
        {
            angle = Av1IntraPredictor.ModeAngle[mode] + (plane == 0 ? _mi.AngleDeltaY : _mi.AngleDeltaUv) * 3;
            needTopRight = angle < 90;
            needBottomLeft = angle > 180;
        }

        var haveTopRight = !needTopRight ? -1
            : Av1IntraEdges.HasTopRight(_sbSize, bsize, _miRow, _miCol, haveTop, rightAvailable, _mi.Partition, txSize, blkRow, blkCol, ssx, ssy) ? 1 : 0;
        var haveBottomLeft = !needBottomLeft ? -1
            : Av1IntraEdges.HasBottomLeft(_sbSize, bsize, _miRow, _miCol, bottomAvailable, haveLeft, _mi.Partition, txSize, blkRow, blkCol, ssx, ssy) ? 1 : 0;
        var nTopRight = haveTopRight > 0 ? Math.Min(txw, xr) : haveTopRight;
        var nBottomLeft = haveBottomLeft > 0 ? Math.Min(txh, yd) : haveBottomLeft;

        bool needAbove = true, needLeft = true;
        if (!filterIntra)
        {
            needAbove = angle < 180;
            needLeft = angle > 90;
        }

        if ((!needAbove && nLeft == 0) || (!needLeft && nTop == 0))
        {
            var value = needLeft ? nTop > 0 ? samples[at - stride] : (byte)129 : nLeft > 0 ? samples[at - 1] : (byte)127;
            Av1IntraPredictor.Fill(dst, stride, txw, txh, value);
            return;
        }

        const int origin = Av1IntraPredictor.Origin;
        var above = _aboveEdge.AsSpan();
        var left = _leftEdge.AsSpan();
        left.Fill(129);
        above.Fill(127);
        if (needLeft)
        {
            var needed = txh + (nBottomLeft >= 0 ? txw : 0);
            if (nLeft > 0)
            {
                var count = nLeft + (nBottomLeft > 0 ? nBottomLeft : 0);
                // The bottom left may give more samples than a block taller than wide needs: libaom copies them all.
                for (var i = 0; i < count; i++)
                    left[origin + i] = samples[at + i * stride - 1];
                if (count < needed)
                    left.Slice(origin + count, needed - count).Fill(left[origin + count - 1]);
            }
            else if (nTop > 0)
            {
                left.Slice(origin, needed).Fill(samples[at - stride]);
            }
        }

        if (needAbove)
        {
            var needed = txw + (nTopRight >= 0 ? txh : 0);
            if (nTop > 0)
            {
                var count = nTop + (nTopRight > 0 ? nTopRight : 0);
                samples.AsSpan(at - stride, count).CopyTo(above[origin..]);
                if (count < needed)
                    above.Slice(origin + count, needed - count).Fill(above[origin + count - 1]);
            }
            else if (nLeft > 0)
            {
                above.Slice(origin, needed).Fill(samples[at - 1]);
            }
        }

        SetCorner(samples, at, stride, nTop, nLeft);
        if (filterIntra)
        {
            Av1IntraPredictor.FilterIntra(dst, stride, txw, txh, above, left, _mi.FilterIntraMode);
            return;
        }

        bool upsampleAbove = false, upsampleLeft = false;
        if (_sequence.EnableIntraEdgeFilter)
        {
            var smooth = NeighbourIsSmooth(plane);
            var needRight = angle < 90;
            var needBottom = angle > 180;
            if (angle != 90 && angle != 180)
            {
                if (needAbove && needLeft && txw + txh >= 24)
                {
                    var corner = (byte)((left[origin] * 5 + above[origin - 1] * 6 + above[origin] * 5 + 8) >> 4);
                    above[origin - 1] = corner;
                    left[origin - 1] = corner;
                }

                if (needAbove && nTop > 0)
                    Av1IntraEdges.FilterEdge(above.Slice(origin - 1, nTop + 1 + (needRight ? txh : 0)), Av1IntraEdges.FilterStrength(txw, txh, angle - 90, smooth));
                if (needLeft && nLeft > 0)
                    Av1IntraEdges.FilterEdge(left.Slice(origin - 1, nLeft + 1 + (needBottom ? txw : 0)), Av1IntraEdges.FilterStrength(txh, txw, angle - 180, smooth));
            }

            upsampleAbove = Av1IntraEdges.UseUpsample(txw, txh, angle - 90, smooth);
            if (needAbove && upsampleAbove)
                Av1IntraEdges.Upsample(above, origin, txw + (needRight ? txh : 0));
            upsampleLeft = Av1IntraEdges.UseUpsample(txh, txw, angle - 180, smooth);
            if (needLeft && upsampleLeft)
                Av1IntraEdges.Upsample(left, origin, txh + (needBottom ? txw : 0));
        }

        Av1IntraPredictor.Directional(dst, stride, txw, txh, above, left, upsampleAbove, upsampleLeft, angle);
    }

    /// <summary><c>get_intra_edge_filter_type</c>: whether the block above or to the left predicts smoothly.</summary>
    private bool NeighbourIsSmooth(int plane)
    {
        var above = plane == 0 ? _aboveMi : _chromaAboveMi;
        var left = plane == 0 ? _leftMi : _chromaLeftMi;
        return IsSmooth(above, plane) || IsSmooth(left, plane);
    }

    private static bool IsSmooth(Av1ModeInfo? block, int plane)
    {
        if (block is null)
            return false;
        if (plane > 0 && block.UseIntrabc)
            return false;
        var mode = plane == 0 ? block.Mode : block.UvMode;
        return mode is Av1IntraPredictor.SmoothPred or Av1IntraPredictor.SmoothVPred or Av1IntraPredictor.SmoothHPred;
    }
}
