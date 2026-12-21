// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Quantization, segmentation, delta q and lf, loop filter, CDEF and loop restoration modes: libaom's
///     <c>setup_quantization</c>, <c>setup_segmentation</c>, <c>setup_loopfilter</c>, <c>setup_cdef</c> and
///     <c>decode_restoration_mode</c>.
/// </summary>
internal static partial class Av1FrameHeaderReader
{
    private static readonly int[] SegmentFeatureMax = [255, 63, 63, 63, 63, 7, 0, 0];
    private static readonly int[] SegmentFeatureBits = [8, 6, 6, 6, 6, 3, 0, 0];

    private static void ReadQuantization(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        frame.BaseQIndex = bits.Literal(8);
        frame.DeltaQYDc = bits.DeltaQ();
        if (sequence.Planes > 1)
        {
            var separate = sequence.SeparateUvDeltaQ && bits.Flag();
            frame.DeltaQUDc = bits.DeltaQ();
            frame.DeltaQUAc = bits.DeltaQ();
            frame.DeltaQVDc = separate ? bits.DeltaQ() : frame.DeltaQUDc;
            frame.DeltaQVAc = separate ? bits.DeltaQ() : frame.DeltaQUAc;
        }

        frame.UsingQmatrix = bits.Flag();
        if (!frame.UsingQmatrix)
            return;
        frame.QmLevelY = bits.Literal(4);
        frame.QmLevelU = bits.Literal(4);
        frame.QmLevelV = sequence.SeparateUvDeltaQ ? bits.Literal(4) : frame.QmLevelU;
    }

    private static void ReadSegmentation(ref Av1HeaderBits bits, Av1FrameHeader frame)
    {
        frame.SegmentationEnabled = bits.Flag();
        if (!frame.SegmentationEnabled)
            return;

        // A key frame has no primary reference, so the map and the data are always coded.
        frame.SegmentationUpdateMap = true;
        frame.SegmentationUpdateData = true;
        for (var segment = 0; segment < 8; segment++)
        for (var feature = 0; feature < 8; feature++)
        {
            if (!bits.Flag())
                continue;
            frame.SegmentFeatureMask[segment] |= 1 << feature;
            var max = SegmentFeatureMax[feature];
            var data = feature < Av1FrameHeader.SegmentLevelReferenceFrame
                ? bits.InverseSignedLiteral(SegmentFeatureBits[feature])
                : bits.Literal(SegmentFeatureBits[feature]);
            frame.SegmentFeatureData[segment, feature] = Math.Clamp(data, -max, max);
            frame.SegmentIdPreSkip |= feature >= Av1FrameHeader.SegmentLevelReferenceFrame;
            frame.LastActiveSegmentId = segment;
        }
    }

    private static void ReadDeltaQAndLossless(ref Av1HeaderBits bits, Av1FrameHeader frame)
    {
        frame.DeltaQPresent = frame.BaseQIndex > 0 && bits.Flag();
        if (frame.DeltaQPresent)
        {
            frame.DeltaQRes = 1 << bits.Literal(2);
            frame.DeltaLfPresent = !frame.AllowIntrabc && bits.Flag();
            if (frame.DeltaLfPresent)
            {
                frame.DeltaLfRes = 1 << bits.Literal(2);
                frame.DeltaLfMulti = bits.Flag();
            }
        }

        var coded = true;
        for (var segment = 0; segment < 8; segment++)
        {
            var qindex = frame.SegmentFeatureActive(segment, Av1FrameHeader.SegmentLevelAltQ)
                ? Math.Clamp(frame.BaseQIndex + frame.SegmentFeatureData[segment, Av1FrameHeader.SegmentLevelAltQ], 0, 255)
                : frame.BaseQIndex;
            frame.SegmentQIndex[segment] = qindex;
            frame.SegmentLossless[segment] = qindex == 0 && frame.DeltaQYDc == 0 && frame.DeltaQUDc == 0 &&
                                             frame.DeltaQUAc == 0 && frame.DeltaQVDc == 0 && frame.DeltaQVAc == 0;
            if (segment == 0 || frame.SegmentationEnabled)
                coded &= frame.SegmentLossless[segment];
        }

        frame.CodedLossless = coded;
        frame.AllLossless = coded && !frame.SuperresScaled;
    }

    private static void ReadLoopFilter(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        if (frame.AllowIntrabc || frame.CodedLossless)
            return;
        frame.LoopFilterLevel[0] = bits.Literal(6);
        frame.LoopFilterLevel[1] = bits.Literal(6);
        if (sequence.Planes > 1 && (frame.LoopFilterLevel[0] != 0 || frame.LoopFilterLevel[1] != 0))
        {
            frame.LoopFilterLevelU = bits.Literal(6);
            frame.LoopFilterLevelV = bits.Literal(6);
        }

        frame.LoopFilterSharpness = bits.Literal(3);
        frame.LoopFilterDeltaEnabled = bits.Flag();
        if (!frame.LoopFilterDeltaEnabled)
            return;
        frame.LoopFilterDeltaUpdate = bits.Flag();
        if (!frame.LoopFilterDeltaUpdate)
            return;
        for (var i = 0; i < 8; i++)
            if (bits.Flag())
                frame.LoopFilterRefDeltas[i] = bits.InverseSignedLiteral(6);
        for (var i = 0; i < 2; i++)
            if (bits.Flag())
                frame.LoopFilterModeDeltas[i] = bits.InverseSignedLiteral(6);
    }

    private static void ReadCdef(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        frame.CdefDamping = bits.Literal(2) + 3;
        frame.CdefBits = bits.Literal(2);
        for (var i = 0; i < 1 << frame.CdefBits; i++)
        {
            frame.CdefStrengths[i] = bits.Literal(6);
            frame.CdefUvStrengths[i] = sequence.Planes > 1 ? bits.Literal(6) : 0;
        }
    }

    private static void ReadRestorationMode(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        var anyRestored = false;
        var chromaNone = true;
        for (var plane = 0; plane < sequence.Planes; plane++)
        {
            frame.RestorationType[plane] = bits.Flag() ? bits.Flag() ? 2 : 1 : bits.Flag() ? 3 : 0;
            if (frame.RestorationType[plane] == 0)
                continue;
            anyRestored = true;
            chromaNone &= plane == 0;
        }

        if (!anyRestored)
            return;
        var size = sequence.SuperblockSize;
        if (size == 64)
            size <<= bits.Bit();
        if (size > 64)
            size <<= bits.Bit();
        frame.RestorationUnitSize[0] = size;
        if (sequence.Planes == 1)
            return;
        var shift = Math.Min(sequence.SubsamplingX, sequence.SubsamplingY);
        frame.RestorationUnitSize[1] = shift != 0 && !chromaNone ? size >> (bits.Bit() * shift) : size;
        frame.RestorationUnitSize[2] = frame.RestorationUnitSize[1];
    }
}
