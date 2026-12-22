// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>The mode info of an intra frame's block, <c>read_intra_frame_mode_info</c>.</summary>
internal sealed partial class Av1TileDecoder
{
    private const int DcPred = 0;
    private const int VPred = 1;
    private const int D67Pred = 8;

    /// <summary><c>intra_mode_context</c>: the KF y mode CDF a neighbour's mode selects.</summary>
    private static ReadOnlySpan<byte> IntraModeContext => [0, 1, 2, 3, 4, 4, 4, 4, 3, 0, 1, 2, 0];

    private void ReadIntraFrameModeInfo()
    {
        if (_frame.SegmentIdPreSkip)
            _mi.SegmentId = ReadIntraSegmentId(false);
        _mi.Skip = ReadSkip();
        if (!_frame.SegmentIdPreSkip)
            _mi.SegmentId = ReadIntraSegmentId(_mi.Skip);
        ReadCdef();
        ReadDeltaQAndLf();
        _mi.CurrentQIndex = _currentBaseQIndex;

        if (_frame.AllowIntrabc)
        {
            _mi.UseIntrabc = _reader.Flag(_cdf.IntraBc());
            if (_mi.UseIntrabc)
            {
                _mi.Mode = DcPred;
                _mi.UvMode = DcPred;
                ReadIntrabcVector();
                return;
            }
        }

        var above = _aboveMi?.Mode ?? DcPred;
        var left = _leftMi?.Mode ?? DcPred;
        _mi.Mode = _reader.Symbol(_cdf.KfYMode(IntraModeContext[above], IntraModeContext[left]), 13);
        var useAngleDelta = _mi.BlockSize >= Av1Blocks.Block8X8;
        _mi.AngleDeltaY = useAngleDelta && IsDirectional(_mi.Mode) ? ReadAngleDelta(_mi.Mode) : 0;

        if (_planes > 1 && _chromaRef)
        {
            var cflAllowed = IsCflAllowed() ? 1 : 0;
            _mi.UvMode = _reader.Symbol(_cdf.UvMode(cflAllowed, _mi.Mode), 14 - (1 - cflAllowed));
            if (_mi.UvMode == Av1ModeInfo.UvCfl)
                ReadCflAlphas();
            _mi.AngleDeltaUv = useAngleDelta && IsDirectional(_mi.UvAsYMode) ? ReadAngleDelta(_mi.UvMode) : 0;
        }
        else
        {
            _mi.UvMode = DcPred;
        }

        if (_frame.AllowScreenContentTools && Av1Blocks.Wide(_mi.BlockSize) <= 64 && Av1Blocks.High(_mi.BlockSize) <= 64
            && _mi.BlockSize >= Av1Blocks.Block8X8)
            ReadPaletteModeInfo();

        if (_mi.Mode == DcPred && _mi.PaletteSizeY == 0 && _sequence.EnableFilterIntra
            && Av1Blocks.Wide(_mi.BlockSize) <= 32 && Av1Blocks.High(_mi.BlockSize) <= 32)
        {
            _mi.UseFilterIntra = _reader.Flag(_cdf.FilterIntra(_mi.BlockSize));
            if (_mi.UseFilterIntra)
                _mi.FilterIntraMode = _reader.Symbol(_cdf.FilterIntraMode(), 5);
        }
    }

    private static bool IsDirectional(int mode) => mode is >= VPred and <= D67Pred;

    private int ReadAngleDelta(int mode) => _reader.Symbol(_cdf.AngleDelta(mode - VPred), 7) - 3;

    /// <summary><c>is_cfl_allowed</c>.</summary>
    private bool IsCflAllowed() => Lossless
        ? Av1Blocks.Subsampled(_mi.BlockSize, _ssx, _ssy) == Av1Blocks.Block4X4
        : Av1Blocks.Wide(_mi.BlockSize) <= 32 && Av1Blocks.High(_mi.BlockSize) <= 32;

    /// <summary><c>read_cfl_alphas</c>: a joint sign, then the magnitude of each non-zero one.</summary>
    private void ReadCflAlphas()
    {
        var jointSign = _reader.Symbol(_cdf.CflSign(), 8);
        var signU = ((jointSign + 1) * 11) >> 5;
        var signV = jointSign + 1 - 3 * signU;
        var index = 0;
        if (signU != 0)
            index = _reader.Symbol(_cdf.CflAlpha(jointSign + 1 - 3), 16) << 4;
        if (signV != 0)
            index += _reader.Symbol(_cdf.CflAlpha(signV * 3 + signU - 3), 16);
        _mi.CflAlphaIndex = index;
        _mi.CflAlphaSigns = jointSign;
    }

    /// <summary><c>read_skip_txfm</c>.</summary>
    private bool ReadSkip()
    {
        if (_frame.SegmentFeatureActive(_mi.SegmentId, Av1FrameHeader.SegmentLevelSkip))
            return true;
        var context = (_aboveMi?.Skip == true ? 1 : 0) + (_leftMi?.Skip == true ? 1 : 0);
        return _reader.Flag(_cdf.Skip(context));
    }

    /// <summary><c>read_intra_segment_id</c>, from the spatial prediction of the neighbours' segments.</summary>
    private int ReadIntraSegmentId(bool skip)
    {
        if (!_frame.SegmentationEnabled)
            return 0;
        const int unavailable = 255;
        var upLeft = _upAvailable && _leftAvailable ? _segmentMap[(_miRow - 1) * _miCols + _miCol - 1] : unavailable;
        var up = _upAvailable ? _segmentMap[(_miRow - 1) * _miCols + _miCol] : unavailable;
        var left = _leftAvailable ? _segmentMap[_miRow * _miCols + _miCol - 1] : unavailable;
        var cdfIndex = upLeft == unavailable ? 0
            : upLeft == up && upLeft == left ? 2
            : upLeft == up || upLeft == left || up == left ? 1
            : 0;
        var predicted = up == unavailable ? left == unavailable ? 0 : left
            : left == unavailable ? up
            : upLeft == up ? up
            : left;

        int segment;
        if (skip)
        {
            segment = predicted;
        }
        else
        {
            var coded = _reader.Symbol(_cdf.SegmentId(cdfIndex), 8);
            segment = NegDeinterleave(coded, predicted, _frame.LastActiveSegmentId + 1);
            if (segment < 0 || segment > _frame.LastActiveSegmentId)
                throw new ImageDecodeException("An AV1 block codes a segment the frame does not have.");
        }

        var xMis = Math.Min(_bw, _miCols - _miCol);
        var yMis = Math.Min(_bh, _miRows - _miRow);
        for (var y = 0; y < yMis; y++)
            _segmentMap.AsSpan((_miRow + y) * _miCols + _miCol, xMis).Fill((byte)segment);
        return segment;
    }

    /// <summary><c>neg_deinterleave</c>.</summary>
    private static int NegDeinterleave(int diff, int reference, int max)
    {
        if (reference == 0)
            return diff;
        if (reference >= max - 1)
            return max - diff - 1;
        if (2 * reference < max)
        {
            if (diff <= 2 * reference)
                return (diff & 1) != 0 ? reference + ((diff + 1) >> 1) : reference - (diff >> 1);
            return diff;
        }

        if (diff <= 2 * (max - reference - 1))
            return (diff & 1) != 0 ? reference + ((diff + 1) >> 1) : reference - (diff >> 1);
        return max - (diff + 1);
    }

    /// <summary><c>read_cdef</c>: one strength per 64x64 unit, read with the unit's first block that codes coefficients.</summary>
    private void ReadCdef()
    {
        if (_frame.CodedLossless || _frame.AllowIntrabc)
            return;
        if ((_miRow & (_mibSize - 1)) == 0 && (_miCol & (_mibSize - 1)) == 0)
            Array.Clear(_cdefTransmitted);
        var index = _sbSize == Av1Blocks.Block128X128
            ? ((_miCol & 16) != 0 ? 1 : 0) + 2 * ((_miRow & 16) != 0 ? 1 : 0)
            : 0;
        if (_cdefTransmitted[index] || _mi.Skip)
            return;
        var strength = _reader.Literal(_frame.CdefBits);
        _cdefTransmitted[index] = true;
        // The strength belongs to the block at the unit's top left, which a block of 128 shares with the units it spans.
        _grid[(_miRow & ~15) * _miCols + (_miCol & ~15)]!.CdefStrength = strength;
        _observer.Cdef(_miRow & ~15, _miCol & ~15, strength);
    }

    /// <summary><c>read_delta_q_params</c>.</summary>
    private void ReadDeltaQAndLf()
    {
        if (!_frame.DeltaQPresent)
            return;
        var read = (_miRow & (_mibSize - 1)) == 0 && (_miCol & (_mibSize - 1)) == 0
            && (_mi.BlockSize != _sbSize || !_mi.Skip);
        var deltaQ = read ? ReadDelta(_cdf.DeltaQ()) : 0;
        _currentBaseQIndex = Math.Clamp(_currentBaseQIndex + deltaQ * _frame.DeltaQRes, 1, 255);
        if (!_frame.DeltaLfPresent)
            return;
        if (_frame.DeltaLfMulti)
        {
            var count = _planes > 1 ? 4 : 2;
            for (var i = 0; i < count; i++)
            {
                var delta = read ? ReadDelta(_cdf.DeltaLfMulti(i)) : 0;
                _deltaLf[i] = Math.Clamp(_deltaLf[i] + delta * _frame.DeltaLfRes, -63, 63);
            }
        }
        else
        {
            var delta = read ? ReadDelta(_cdf.DeltaLf()) : 0;
            _deltaLfFromBase = Math.Clamp(_deltaLfFromBase + delta * _frame.DeltaLfRes, -63, 63);
        }
    }

    /// <summary><c>read_delta_qindex</c> and <c>read_delta_lflevel</c>: a small magnitude, or an escape to a literal.</summary>
    private int ReadDelta(Span<ushort> cdf)
    {
        var magnitude = _reader.Symbol(cdf, 4);
        if (magnitude == 3)
        {
            var bits = _reader.Literal(3) + 1;
            magnitude = _reader.Literal(bits) + (1 << bits) + 1;
        }

        var negative = magnitude == 0 || _reader.Bit() != 0;
        return negative ? -magnitude : magnitude;
    }
}
