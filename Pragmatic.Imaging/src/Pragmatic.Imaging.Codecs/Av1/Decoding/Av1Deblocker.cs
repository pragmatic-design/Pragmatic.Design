// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The deblocking loop filter of a key frame, libaom's <c>av1_loopfilter.c</c>: every vertical edge of a plane, then
///     every horizontal one, each transform edge filtered as long as the narrower of the transforms beside it allows. A
///     key frame's blocks are all intra, so none counts as skipped here, and a frame with intra block copy is never
///     filtered.
/// </summary>
internal sealed class Av1Deblocker
{
    private const int MaxLoopFilter = 63;

    /// <summary><c>tx_dim_to_filter_length</c>.</summary>
    private static ReadOnlySpan<byte> LumaFilterLength => [4, 8, 14, 14, 14];

    private static readonly int[] SegmentFeatureByPlane = [1, 2, 3, 3, 4, 4];
    private static readonly int[] DeltaLfIndexByPlane = [0, 1, 2, 2, 3, 3];

    private readonly Av1SequenceHeader _sequence;
    private readonly Av1FrameHeader _frame;
    private readonly Av1ModeInfo?[] _grid;
    private readonly int _miCols;
    private readonly int[] _limit = new int[MaxLoopFilter + 1];
    private readonly int[] _blimit = new int[MaxLoopFilter + 1];

    private Av1Deblocker(Av1SequenceHeader sequence, Av1FrameHeader frame, Av1ModeInfo?[] grid)
    {
        _sequence = sequence;
        _frame = frame;
        _grid = grid;
        _miCols = frame.MiCols;

        // update_sharpness
        var sharpness = frame.LoopFilterSharpness;
        for (var level = 0; level <= MaxLoopFilter; level++)
        {
            var inside = level >> ((sharpness > 0 ? 1 : 0) + (sharpness > 4 ? 1 : 0));
            if (sharpness > 0)
                inside = Math.Min(inside, 9 - sharpness);
            inside = Math.Max(inside, 1);
            _limit[level] = inside;
            _blimit[level] = 2 * (level + 2) + inside;
        }
    }

    /// <summary>Filters <paramref name="picture" /> in place, as <c>av1_loop_filter_frame</c> does.</summary>
    public static void Apply(Av1Frame picture, Av1SequenceHeader sequence, Av1FrameHeader frame, Av1ModeInfo?[] grid)
    {
        if (frame.AllowIntrabc || (frame.LoopFilterLevel[0] == 0 && frame.LoopFilterLevel[1] == 0))
            return;
        var deblocker = new Av1Deblocker(sequence, frame, grid);
        for (var plane = 0; plane < picture.Planes; plane++)
        {
            if ((plane == 1 && frame.LoopFilterLevelU == 0) || (plane == 2 && frame.LoopFilterLevelV == 0))
                continue;
            deblocker.FilterPlane(picture, plane, vertical: true);
            deblocker.FilterPlane(picture, plane, vertical: false);
        }
    }

    /// <summary>
    ///     <c>av1_filter_block_plane_vert</c> and <c>_horz</c> over the whole plane: each row (or column) of 4x4 units
    ///     steps by the transform it is in.
    /// </summary>
    private void FilterPlane(Av1Frame picture, int plane, bool vertical)
    {
        var ssx = plane == 0 ? 0 : _sequence.SubsamplingX;
        var ssy = plane == 0 ? 0 : _sequence.SubsamplingY;
        var unitsWide = (_frame.MiCols + ssx) >> ssx;
        var unitsHigh = (_frame.MiRows + ssy) >> ssy;
        var stride = picture.Stride[plane];
        var samples = picture.Samples[plane];
        var outer = vertical ? unitsHigh : unitsWide;
        var inner = vertical ? unitsWide : unitsHigh;
        for (var line = 0; line < outer; line++)
        {
            for (var step = 0; step < inner;)
            {
                var x = (vertical ? step : line) * 4;
                var y = (vertical ? line : step) * 4;
                var txSize = Parameters(picture, plane, ssx, ssy, vertical, x, y, out var length, out var level);
                if (length != 0)
                {
                    var at = y * stride + x;
                    var across = vertical ? 1 : stride;
                    var along = vertical ? stride : 1;
                    var blimit = _blimit[level];
                    var limit = _limit[level];
                    var thresh = level >> 4;
                    switch (length)
                    {
                        case 4:
                            Av1EdgeFilters.Filter4(samples, at, across, along, blimit, limit, thresh);
                            break;
                        case 6:
                            Av1EdgeFilters.Filter6(samples, at, across, along, blimit, limit, thresh);
                            break;
                        case 8:
                            Av1EdgeFilters.Filter8(samples, at, across, along, blimit, limit, thresh);
                            break;
                        default:
                            Av1EdgeFilters.Filter14(samples, at, across, along, blimit, limit, thresh);
                            break;
                    }
                }

                step += vertical ? Av1TxSizes.WideUnits(txSize) : Av1TxSizes.HighUnits(txSize);
            }
        }
    }

    /// <summary>
    ///     <c>set_lpf_parameters</c>: the transform at (<paramref name="x" />, <paramref name="y" />), and whether the edge
    ///     before it is filtered, with which length and level. A sample past the picture is not filtered.
    /// </summary>
    private int Parameters(
        Av1Frame picture, int plane, int ssx, int ssy, bool vertical, int x, int y, out int length, out int level)
    {
        length = 0;
        level = 0;
        if (x >= picture.Width[plane] || y >= picture.Height[plane])
            return Av1TxSizes.Tx4X4;

        // A chroma sample takes the bottom right luma block of the 8x8 it covers.
        var miRow = ssy | ((y << ssy) >> 2);
        var miCol = ssx | ((x << ssx) >> 2);
        var mi = _grid[miRow * _miCols + miCol]!;
        var txSize = TransformSize(mi, plane, ssx, ssy);
        var coordinate = vertical ? x : y;
        var txMask = (vertical ? Av1TxSizes.Wide[txSize] : Av1TxSizes.High[txSize]) - 1;
        if ((coordinate & txMask) != 0 || coordinate == 0)
            return txSize;

        var direction = vertical ? 0 : 1;
        var currentLevel = FilterLevel(mi, plane, direction);
        var previous = vertical
            ? _grid[miRow * _miCols + miCol - (1 << ssx)]!
            : _grid[(miRow - (1 << ssy)) * _miCols + miCol]!;
        var previousLevel = FilterLevel(previous, plane, direction);
        if (currentLevel == 0 && previousLevel == 0)
            return txSize;

        var previousTx = TransformSize(previous, plane, ssx, ssy);
        var dimension = vertical
            ? Math.Min(Av1TxSizes.WideLog2[txSize], Av1TxSizes.WideLog2[previousTx]) - 2
            : Math.Min(Av1TxSizes.HighLog2[txSize], Av1TxSizes.HighLog2[previousTx]) - 2;
        length = plane != 0 ? (dimension == 0 ? 4 : 6) : LumaFilterLength[dimension];
        level = currentLevel != 0 ? currentLevel : previousLevel;
        return txSize;
    }

    /// <summary><c>get_transform_size</c> for an intra block.</summary>
    private int TransformSize(Av1ModeInfo mi, int plane, int ssx, int ssy)
    {
        if (_frame.SegmentLossless[mi.SegmentId])
            return Av1TxSizes.Tx4X4;
        return plane == 0 ? mi.TxSize : Av1TxSizes.MaxChroma(mi.BlockSize, ssx, ssy);
    }

    /// <summary><c>get_filter_level</c> for an intra block, folding in <c>av1_loop_filter_frame_init</c>.</summary>
    private int FilterLevel(Av1ModeInfo mi, int plane, int direction)
    {
        var baseLevel = plane switch
        {
            0 => _frame.LoopFilterLevel[direction],
            1 => _frame.LoopFilterLevelU,
            _ => _frame.LoopFilterLevelV,
        };
        var level = baseLevel;
        if (_frame.DeltaLfPresent)
        {
            var delta = _frame.DeltaLfMulti ? mi.DeltaLf[DeltaLfIndexByPlane[plane * 2 + direction]] : mi.DeltaLfFromBase;
            level = Math.Clamp(delta + baseLevel, 0, MaxLoopFilter);
        }

        var feature = SegmentFeatureByPlane[plane * 2 + direction];
        if (_frame.SegmentFeatureActive(mi.SegmentId, feature))
            level = Math.Clamp(level + _frame.SegmentFeatureData[mi.SegmentId, feature], 0, MaxLoopFilter);

        if (_frame.LoopFilterDeltaEnabled)
        {
            var scale = 1 << (level >> 5);
            level = Math.Clamp(level + _frame.LoopFilterRefDeltas[0] * scale, 0, MaxLoopFilter);
        }

        return level;
    }
}
