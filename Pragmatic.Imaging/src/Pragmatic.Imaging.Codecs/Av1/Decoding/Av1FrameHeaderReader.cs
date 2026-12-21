// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reads the uncompressed header of a frame (section 5.9) as libaom's <c>read_uncompressed_header</c> does. Only a
///     shown key frame is accepted: a still picture is one, and the inter tools are outside this decoder.
/// </summary>
internal static partial class Av1FrameHeaderReader
{
    private const int KeyFrame = 0;

    /// <summary>
    ///     Reads the header at the start of <paramref name="payload" /> and returns it, with the bytes it took:
    ///     <paramref name="trailingBits" /> for a frame header OBU, byte alignment for the header of a frame OBU.
    /// </summary>
    public static Av1FrameHeader Read(
        ReadOnlySpan<byte> payload, Av1SequenceHeader sequence, int temporalId, int spatialId, bool trailingBits,
        out int headerBytes)
    {
        var bits = new Av1HeaderBits(payload);
        var frame = new Av1FrameHeader();
        ReadFrameType(ref bits, sequence, frame);
        ReadFeatureFlags(ref bits, sequence, frame, temporalId, spatialId);
        ReadFrameSize(ref bits, sequence, frame);
        if (frame.AllowScreenContentTools && !frame.SuperresScaled)
            frame.AllowIntrabc = bits.Flag();
        frame.DisableFrameEndUpdateCdf = sequence.ReducedStillPictureHeader || frame.DisableCdfUpdate || bits.Flag();
        ReadTileInfo(ref bits, sequence, frame);
        ReadQuantization(ref bits, sequence, frame);
        ReadSegmentation(ref bits, frame);
        ReadDeltaQAndLossless(ref bits, frame);
        ReadLoopFilter(ref bits, sequence, frame);
        if (!frame.CodedLossless && sequence.EnableCdef && !frame.AllowIntrabc)
            ReadCdef(ref bits, sequence, frame);
        if (!frame.AllLossless && sequence.EnableRestoration && !frame.AllowIntrabc)
            ReadRestorationMode(ref bits, sequence, frame);
        frame.TxMode = frame.CodedLossless ? 0 : bits.Flag() ? 2 : 1;
        frame.ReducedTxSet = bits.Flag();
        if (sequence.FilmGrainParamsPresent && (frame.ShowFrame || frame.ShowableFrame))
            ReadFilmGrain(ref bits, sequence, frame.FilmGrain);
        if (trailingBits)
            Av1SequenceHeaderReader.CheckTrailingBits(ref bits);
        else
        {
            while (bits.BitPosition % 8 != 0)
                if (bits.Bit() != 0)
                    throw new ImageDecodeException("The AV1 frame header is not followed by zero bits.");
        }

        headerBytes = bits.BytesRead;
        return frame;
    }

    private static void ReadFrameType(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        if (sequence.ReducedStillPictureHeader)
        {
            frame.FrameType = KeyFrame;
            frame.ShowFrame = true;
            frame.ErrorResilientMode = true;
            return;
        }

        if (bits.Flag())
            throw new ImageDecodeException("An AV1 frame that shows an earlier frame is not a still picture.");
        frame.FrameType = bits.Literal(2);
        frame.ShowFrame = bits.Flag();
        if (frame.FrameType != KeyFrame || !frame.ShowFrame)
            throw new ImageDecodeException("Only a shown AV1 key frame is decoded: inter frames are not supported.");
        if (sequence.DecoderModelInfoPresent && !sequence.EqualPictureInterval)
            bits.UnsignedLiteral(sequence.FramePresentationTimeLength);
        frame.ErrorResilientMode = true;
    }

    private static void ReadFeatureFlags(
        ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame, int temporalId, int spatialId)
    {
        frame.DisableCdfUpdate = bits.Flag();
        frame.AllowScreenContentTools = sequence.ForceScreenContentTools == 2
            ? bits.Flag()
            : sequence.ForceScreenContentTools != 0;
        if (frame.AllowScreenContentTools)
            frame.ForceIntegerMv = sequence.ForceIntegerMv == 2 ? bits.Flag() : sequence.ForceIntegerMv != 0;

        var sizeOverride = false;
        if (!sequence.ReducedStillPictureHeader)
        {
            if (sequence.FrameIdNumbersPresent)
                bits.Literal(sequence.FrameIdLength);
            sizeOverride = bits.Flag();
            frame.OrderHint = bits.Literal(sequence.OrderHintBits);
        }

        if (sequence.DecoderModelInfoPresent && bits.Flag())
            for (var point = 0; point < sequence.OperatingPoints; point++)
            {
                var idc = sequence.OperatingPointIdc[point];
                var inPoint = idc == 0 || (((idc >> temporalId) & 1) != 0 && ((idc >> (spatialId + 8)) & 1) != 0);
                if (sequence.DecoderModelPresentForPoint[point] != 0 && inPoint)
                    bits.UnsignedLiteral(sequence.BufferRemovalTimeLength);
            }

        frame.RefreshFrameFlags = 0xFF;
        frame.Width = sizeOverride ? -1 : sequence.MaxFrameWidth;
        frame.Height = sizeOverride ? -1 : sequence.MaxFrameHeight;
    }

    private static void ReadFrameSize(ref Av1HeaderBits bits, Av1SequenceHeader sequence, Av1FrameHeader frame)
    {
        if (frame.Width < 0)
        {
            frame.Width = bits.Literal(sequence.WidthBits) + 1;
            frame.Height = bits.Literal(sequence.HeightBits) + 1;
            if (frame.Width > sequence.MaxFrameWidth || frame.Height > sequence.MaxFrameHeight)
                throw new ImageDecodeException("The AV1 frame is larger than its sequence allows.");
        }

        frame.UpscaledWidth = frame.Width;
        if (sequence.EnableSuperres && bits.Flag())
        {
            frame.SuperresDenominator = bits.Literal(3) + 9;
            var minimum = Math.Min(16, frame.Width);
            frame.Width = Math.Max((frame.Width * 8 + frame.SuperresDenominator / 2) / frame.SuperresDenominator, minimum);
        }

        frame.RenderWidth = frame.UpscaledWidth;
        frame.RenderHeight = frame.Height;
        if (bits.Flag())
        {
            frame.RenderWidth = bits.Literal(16) + 1;
            frame.RenderHeight = bits.Literal(16) + 1;
        }
    }
}
