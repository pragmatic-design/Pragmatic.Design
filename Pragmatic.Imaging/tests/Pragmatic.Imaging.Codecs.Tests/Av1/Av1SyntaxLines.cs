using System.Globalization;
using System.Text;
using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Tests.Av1;

/// <summary>
///     Writes what the managed decoder reads in the line format of <c>scripts/av1-references/syntax_dump.h</c>, so
///     its record and libaom's can be compared line by line.
/// </summary>
internal sealed partial class Av1SyntaxLines : IAv1SyntaxObserver
{
    private readonly StringBuilder _line = new();

    public List<string> Lines { get; } = [];

    public void Headers(Av1SequenceHeader s, Av1FrameHeader f)
    {
        Append($"S profile={s.Profile} still={B(s.StillPicture)} reduced={B(s.ReducedStillPictureHeader)} ");
        Append($"timing={B(s.TimingInfoPresent)} decoder_model={B(s.DecoderModelInfoPresent)} ");
        Append($"operating_points={s.OperatingPoints} idc={s.OperatingPointIdc[0]} level={s.SequenceLevel} tier={s.Tier} ");
        Append($"width_bits={s.WidthBits} height_bits={s.HeightBits} max={s.MaxFrameWidth}x{s.MaxFrameHeight} ");
        Append($"frame_ids={B(s.FrameIdNumbersPresent)} sb={s.SuperblockSize} filter_intra={B(s.EnableFilterIntra)} ");
        Append($"edge_filter={B(s.EnableIntraEdgeFilter)} interintra={B(s.EnableInterIntraCompound)} ");
        Append($"masked={B(s.EnableMaskedCompound)} warped={B(s.EnableWarpedMotion)} dual_filter={B(s.EnableDualFilter)} ");
        Append($"order_hint={B(s.EnableOrderHint)} jnt_comp={B(s.EnableJointCompound)} ");
        Append($"ref_frame_mvs={B(s.EnableRefFrameMvs)} screen_content={s.ForceScreenContentTools} ");
        Append($"integer_mv={s.ForceIntegerMv} order_hint_bits={s.OrderHintBits} superres={B(s.EnableSuperres)} ");
        Append($"cdef={B(s.EnableCdef)} restoration={B(s.EnableRestoration)} bit_depth={s.BitDepth} mono={B(s.Monochrome)} ");
        Append($"cicp={s.ColorPrimaries},{s.TransferCharacteristics},{s.MatrixCoefficients} range={B(s.ColorRange)} ");
        Append($"subsampling={s.SubsamplingX},{s.SubsamplingY} chroma_position={s.ChromaSamplePosition} ");
        Append($"separate_uv={B(s.SeparateUvDeltaQ)} film_grain={B(s.FilmGrainParamsPresent)}");
        EndLine();
        FrameLine(s, f);
    }

    private void FrameLine(Av1SequenceHeader s, Av1FrameHeader f)
    {
        Append($"F type={f.FrameType} show={B(f.ShowFrame)} showable={B(f.ShowableFrame)} ");
        Append($"error_resilient={B(f.ErrorResilientMode)} disable_cdf_update={B(f.DisableCdfUpdate)} ");
        Append($"screen_content={B(f.AllowScreenContentTools)} integer_mv={B(f.ForceIntegerMv)} ");
        Append($"order_hint={f.OrderHint} primary_ref={f.PrimaryRefFrame} refresh={f.RefreshFrameFlags} ");
        // libaom leaves the denominator at zero when the sequence does not enable superres.
        Append($"size={f.Width}x{f.Height} upscaled={f.UpscaledWidth} superres_denominator={(s.EnableSuperres ? f.SuperresDenominator : 0)} ");
        Append($"render={f.RenderWidth}x{f.RenderHeight} intrabc={B(f.AllowIntrabc)} ");
        Append($"disable_frame_end_update={B(f.DisableFrameEndUpdateCdf)} tiles={f.TileCols}x{f.TileRows} ");
        Append($"uniform={B(f.UniformTileSpacing)}");
        Append($" col_starts={List(f.TileColStarts.AsSpan(0, f.TileCols + 1))}");
        Append($" row_starts={List(f.TileRowStarts.AsSpan(0, f.TileRows + 1))}");
        if (f.TileCols * f.TileRows > 1)
            Append($" context_tile={f.ContextUpdateTileId} tile_size_bytes={f.TileSizeBytes}");
        Append($" q={f.BaseQIndex} dq={f.DeltaQYDc},{f.DeltaQUDc},{f.DeltaQUAc},{f.DeltaQVDc},{f.DeltaQVAc}");
        Append($" qm={B(f.UsingQmatrix)}");
        if (f.UsingQmatrix)
            Append($" qm_levels={f.QmLevelY},{f.QmLevelU},{f.QmLevelV}");
        SegmentationPart(f);
        Append($" delta_q={B(f.DeltaQPresent)}");
        if (f.DeltaQPresent)
            Append($" delta_q_res={f.DeltaQRes} delta_lf={B(f.DeltaLfPresent)} delta_lf_res={f.DeltaLfRes} delta_lf_multi={B(f.DeltaLfMulti)}");
        Append($" coded_lossless={B(f.CodedLossless)} all_lossless={B(f.AllLossless)}");
        FilterPart(s, f);
        Append($" tx_mode={f.TxMode} reduced_tx_set={B(f.ReducedTxSet)}");
        GrainPart(f.FilmGrain);
        EndLine();
    }

    private void SegmentationPart(Av1FrameHeader f)
    {
        Append($" segmentation={B(f.SegmentationEnabled)}");
        if (!f.SegmentationEnabled)
            return;
        Append($" segment_map={B(f.SegmentationUpdateMap)},{B(f.SegmentationTemporalUpdate)},{B(f.SegmentationUpdateData)}");
        Append($" preskip={B(f.SegmentIdPreSkip)} last_active={f.LastActiveSegmentId}");
        for (var i = 0; i < 8; i++)
        {
            var features = new List<string>();
            for (var j = 0; j < 8; j++)
                if ((f.SegmentFeatureMask[i] & (1 << j)) != 0)
                    features.Add($"{j}:{f.SegmentFeatureData[i, j]}");
            Append($" seg{i}={(features.Count == 0 ? "-" : string.Join(',', features))}");
        }
    }

    private void FilterPart(Av1SequenceHeader s, Av1FrameHeader f)
    {
        if (!f.CodedLossless && !f.AllowIntrabc)
        {
            Append($" lf={f.LoopFilterLevel[0]},{f.LoopFilterLevel[1]}");
            if (s.Planes > 1 && (f.LoopFilterLevel[0] != 0 || f.LoopFilterLevel[1] != 0))
                Append($",{f.LoopFilterLevelU},{f.LoopFilterLevelV}");
            Append($" sharpness={f.LoopFilterSharpness} lf_deltas={B(f.LoopFilterDeltaEnabled)}");
            if (f.LoopFilterDeltaEnabled)
                Append($" lf_update={B(f.LoopFilterDeltaUpdate)} ref_deltas={List(f.LoopFilterRefDeltas)} mode_deltas={List(f.LoopFilterModeDeltas)}");
        }

        if (!f.CodedLossless && s.EnableCdef && !f.AllowIntrabc)
        {
            var count = 1 << f.CdefBits;
            Append($" cdef_damping={f.CdefDamping} cdef_bits={f.CdefBits} cdef={List(f.CdefStrengths.AsSpan(0, count))}");
            if (s.Planes > 1)
                Append($" cdef_uv={List(f.CdefUvStrengths.AsSpan(0, count))}");
        }

        Append($" lr={List(f.RestorationType.AsSpan(0, s.Planes))}");
        foreach (var type in f.RestorationType.AsSpan(0, s.Planes))
            if (type != 0)
            {
                Append($" lr_units={List(f.RestorationUnitSize.AsSpan(0, s.Planes))}");
                break;
            }
    }

    private void GrainPart(Av1FilmGrain g)
    {
        Append($" grain={B(g.ApplyGrain)}");
        if (!g.ApplyGrain)
            return;
        Append($" grain_seed={g.RandomSeed} grain_update={B(g.UpdateParameters)} grain_y={Points(g.ScalingPointsY, g.YPoints)}");
        Append($" grain_cfl={B(g.ChromaScalingFromLuma)} grain_cb={Points(g.ScalingPointsCb, g.CbPoints)}");
        Append($" grain_cr={Points(g.ScalingPointsCr, g.CrPoints)}");
        var luma = 2 * g.ArCoeffLag * (g.ArCoeffLag + 1);
        var chroma = luma + (g.YPoints > 0 ? 1 : 0);
        Append($" grain_shift={g.ScalingShift} grain_lag={g.ArCoeffLag}");
        Append($" grain_ar_y={(g.YPoints > 0 ? List(g.ArCoeffsY.AsSpan(0, luma)) : "")}");
        Append($" grain_ar_cb={(g.CbPoints > 0 || g.ChromaScalingFromLuma ? List(g.ArCoeffsCb.AsSpan(0, chroma)) : "")}");
        Append($" grain_ar_cr={(g.CrPoints > 0 || g.ChromaScalingFromLuma ? List(g.ArCoeffsCr.AsSpan(0, chroma)) : "")}");
        Append($" grain_ar_shift={g.ArCoeffShift} grain_scale_shift={g.GrainScaleShift}");
        if (g.CbPoints > 0)
            Append($" grain_cb_mult={g.CbMult},{g.CbLumaMult},{g.CbOffset}");
        if (g.CrPoints > 0)
            Append($" grain_cr_mult={g.CrMult},{g.CrLumaMult},{g.CrOffset}");
        Append($" grain_overlap={B(g.OverlapFlag)} grain_clip={B(g.ClipToRestrictedRange)}");
    }

    private static string Points(int[,] points, int count)
    {
        var parts = new string[count];
        for (var i = 0; i < count; i++)
            parts[i] = $"{points[i, 0]}:{points[i, 1]}";
        return string.Join(',', parts);
    }

    private static int B(bool value) => value ? 1 : 0;

    private static string List(ReadOnlySpan<int> values)
    {
        var builder = new StringBuilder();
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0)
                builder.Append(',');
            builder.Append(values[i].ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    private void Append(string text) => _line.Append(text);

    private void EndLine()
    {
        Lines.Add(_line.ToString());
        _line.Clear();
    }
}
