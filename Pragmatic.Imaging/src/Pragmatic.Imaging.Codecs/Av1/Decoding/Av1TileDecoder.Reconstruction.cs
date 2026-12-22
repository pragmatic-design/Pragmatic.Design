// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reconstruction into <see cref="_picture" /> when the decoder is given one: the dequantized coefficients of the
///     transform block just read, the inverse transform added to the prediction, and the luma kept for chroma from luma.
/// </summary>
internal sealed partial class Av1TileDecoder
{
    private readonly Av1Frame? _picture;
    private readonly Av1ChromaFromLuma? _cfl;
    private readonly int[] _dequantized = new int[32 * 32];
    private readonly int[] _residual = new int[64 * 64];
    private int _eob;
    private int _dequantizedCount;

    /// <summary>The steps and the matrix of the coefficients <see cref="ReadCoeffsTxb" /> is about to dequantize.</summary>
    private (int Dc, int Ac, int Level) Quantizer(int plane)
    {
        var baseIndex = _frame.DeltaQPresent ? _currentBaseQIndex : _frame.BaseQIndex;
        var segment = _mi.SegmentId;
        var qIndex = _frame.SegmentFeatureActive(segment, Av1FrameHeader.SegmentLevelAltQ)
            ? Math.Clamp(baseIndex + _frame.SegmentFeatureData[segment, Av1FrameHeader.SegmentLevelAltQ], 0, 255)
            : baseIndex;
        var (dcDelta, acDelta) = plane switch
        {
            0 => (_frame.DeltaQYDc, 0),
            1 => (_frame.DeltaQUDc, _frame.DeltaQUAc),
            _ => (_frame.DeltaQVDc, _frame.DeltaQVAc),
        };
        var level = _frame.UsingQmatrix && !Lossless
            ? plane switch { 0 => _frame.QmLevelY, 1 => _frame.QmLevelU, _ => _frame.QmLevelV }
            : Av1Dequantizer.FlatLevel;
        return (Av1Dequantizer.DcStep(qIndex, dcDelta), Av1Dequantizer.AcStep(qIndex, acDelta), level);
    }

    /// <summary>
    ///     <c>inverse_transform_block</c>: adds the residual of the coefficients just read to the prediction at
    ///     <paramref name="blkRow" />, <paramref name="blkCol" />, then clears them for the next block.
    /// </summary>
    private void AddResidual(int plane, int blkRow, int blkCol, int txSize, int txType)
    {
        if (_eob == 0)
            return;
        int width = Av1TxSizes.Wide[txSize], height = Av1TxSizes.High[txSize];
        var residual = _residual.AsSpan(0, width * height);
        var coefficients = _dequantized.AsSpan(0, _dequantizedCount);
        if (Lossless)
            Av1InverseTransform.InverseWalshHadamard(coefficients, residual);
        else
            Av1InverseTransform.Inverse(coefficients, txSize, txType, 8, residual);

        var stride = _picture!.Stride[plane];
        var dst = _picture.Samples[plane].AsSpan(PlaneOrigin(plane) + (blkRow << 2) * stride + (blkCol << 2));
        for (var r = 0; r < height; r++)
        for (var c = 0; c < width; c++)
            dst[r * stride + c] = (byte)Math.Clamp(dst[r * stride + c] + residual[r * width + c], 0, 255);
        coefficients.Clear();
        _eob = 0;
    }

    /// <summary><c>predict_and_reconstruct_intra_block</c>, with the luma kept when a chroma block may predict from it.</summary>
    private void ReconstructIntra(int plane, int blkRow, int blkCol, int txSize, int txType)
    {
        PredictIntra(plane, blkRow, blkCol, txSize);
        if (!_mi.Skip)
            AddResidual(plane, blkRow, blkCol, txSize, txType);
        if (plane == 0 && StoreCflRequired)
        {
            var stride = _picture!.Stride[0];
            var at = PlaneOrigin(0) + (blkRow << 2) * stride + (blkCol << 2);
            _cfl!.Store(_picture.Samples[0].AsSpan(at), stride, blkRow, blkCol, txSize, _mi.BlockSize, _miRow, _miCol);
        }
    }

    /// <summary><c>cfl_store_block</c> after an intra block copy block: its luma as one transform, cut to the frame.</summary>
    private void StoreCflAfterCopy()
    {
        if (!StoreCflRequired)
            return;
        var txSize = _mi.TxSize;
        var width = AlignToTransform(MaxBlockWide(_mi.BlockSize, 0) << 2, Av1TxSizes.WideLog2[txSize]);
        var height = AlignToTransform(MaxBlockHigh(_mi.BlockSize, 0) << 2, Av1TxSizes.HighLog2[txSize]);
        var stored = Av1TxSizes.Tx4X4;
        for (var size = 0; size < Av1TxSizes.Wide.Length; size++)
        {
            if (Av1TxSizes.Wide[size] == width && Av1TxSizes.High[size] == height)
                stored = size;
        }

        _cfl!.Store(_picture!.Samples[0].AsSpan(PlaneOrigin(0)), _picture.Stride[0], 0, 0, stored, _mi.BlockSize, _miRow, _miCol);
    }

    /// <summary>
    ///     <c>dec_build_inter_predictor</c> for intra block copy: each plane copies the decoded area the vector points at.
    ///     The vector is whole luma pixels, so a subsampled plane may land halfway, where libaom averages two or four samples.
    /// </summary>
    private void PredictCopy()
    {
        for (var plane = 0; plane < _planes; plane++)
        {
            if (plane > 0 && !_chromaRef)
                break;
            var ssx = plane == 0 ? 0 : _ssx;
            var ssy = plane == 0 ? 0 : _ssy;
            var width = Math.Max(4, (_bw * 4) >> ssx);
            var height = Math.Max(4, (_bh * 4) >> ssy);
            var stride = _picture!.Stride[plane];
            var samples = _picture.Samples[plane];
            var origin = PlaneOrigin(plane);
            var posX = ((origin % stride) << 4) + _mi.MvCol * (1 << (1 - ssx));
            var posY = ((origin / stride) << 4) + _mi.MvRow * (1 << (1 - ssy));
            var source = (posY >> 4) * stride + (posX >> 4);
            bool halfX = (posX & 15) != 0, halfY = (posY & 15) != 0;
            for (var r = 0; r < height; r++)
            for (var c = 0; c < width; c++)
            {
                var s = source + r * stride + c;
                samples[origin + r * stride + c] = (halfX, halfY) switch
                {
                    (true, true) => (byte)((samples[s] + samples[s + 1] + samples[s + stride] + samples[s + stride + 1] + 2) >> 2),
                    (true, false) => (byte)((samples[s] + samples[s + 1] + 1) >> 1),
                    (false, true) => (byte)((samples[s] + samples[s + stride] + 1) >> 1),
                    _ => samples[s],
                };
            }
        }
    }

    private static int AlignToTransform(int value, int log2) => (value + (1 << log2) - 1) >> log2 << log2;

    /// <summary><c>store_cfl_required</c>.</summary>
    private bool StoreCflRequired =>
        _picture is not null && _planes > 1 && (!_chromaRef || (!_mi.UseIntrabc && _mi.UvMode == Av1ModeInfo.UvCfl));
}
