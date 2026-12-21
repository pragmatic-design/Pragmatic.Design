// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     Reads a sequence header OBU (section 5.5) as libaom's <c>read_sequence_header_obu</c> does, refusing what libaom
///     refuses. Operating point 0 is the one decoded, as libaom's default.
/// </summary>
internal static class Av1SequenceHeaderReader
{
    private const int Level4_0 = 8;
    private const int CicpPrimariesBt709 = 1;
    private const int CicpTransferSrgb = 13;
    private const int CicpMatrixIdentity = 0;
    private const int CicpUnspecified = 2;

    /// <summary>Reads the header and the bytes it took, through its trailing bits.</summary>
    public static Av1SequenceHeader Read(ReadOnlySpan<byte> payload, out int bytesRead)
    {
        var bits = new Av1HeaderBits(payload);
        var header = new Av1SequenceHeader { Profile = bits.Literal(3) };
        if (header.Profile > 2)
            throw new ImageDecodeException($"AV1 profile {header.Profile} does not exist.");
        header.StillPicture = bits.Flag();
        header.ReducedStillPictureHeader = bits.Flag();
        if (!header.StillPicture && header.ReducedStillPictureHeader)
            throw new ImageDecodeException("An AV1 sequence with a reduced header must be a still picture.");

        if (header.ReducedStillPictureHeader)
        {
            header.OperatingPoints = 1;
            header.SequenceLevel = ReadLevel(ref bits);
        }
        else
            ReadOperatingPoints(ref bits, header);

        ReadSequenceFlags(ref bits, header);
        ReadColorConfig(ref bits, header);
        header.FilmGrainParamsPresent = bits.Flag();
        CheckTrailingBits(ref bits);
        bytesRead = bits.BytesRead;
        return header;
    }

    /// <summary><c>trailing_bits()</c>: a one, then zeros to the byte boundary, as libaom checks them.</summary>
    public static void CheckTrailingBits(ref Av1HeaderBits bits)
    {
        var count = 8 - (bits.BitPosition % 8);
        if (bits.Literal(count) != 1 << (count - 1))
            throw new ImageDecodeException("The AV1 header's trailing bits are not a one followed by zeros.");
    }

    private static void ReadOperatingPoints(ref Av1HeaderBits bits, Av1SequenceHeader header)
    {
        header.TimingInfoPresent = bits.Flag();
        var bufferDelayLength = 0;
        if (header.TimingInfoPresent)
        {
            var unitsInTick = bits.UnsignedLiteral(32);
            var timeScale = bits.UnsignedLiteral(32);
            if (unitsInTick == 0 || timeScale == 0)
                throw new ImageDecodeException("An AV1 timing info has a zero tick or time scale.");
            header.EqualPictureInterval = bits.Flag();
            if (header.EqualPictureInterval && bits.Uvlc() == uint.MaxValue)
                throw new ImageDecodeException("An AV1 timing info has an out of range picture interval.");
            header.DecoderModelInfoPresent = bits.Flag();
            if (header.DecoderModelInfoPresent)
            {
                bufferDelayLength = bits.Literal(5) + 1;
                bits.UnsignedLiteral(32);
                header.BufferRemovalTimeLength = bits.Literal(5) + 1;
                header.FramePresentationTimeLength = bits.Literal(5) + 1;
            }
        }

        var displayModelInfoPresent = bits.Flag();
        header.OperatingPoints = bits.Literal(5) + 1;
        for (var i = 0; i < header.OperatingPoints; i++)
        {
            header.OperatingPointIdc[i] = bits.Literal(12);
            var level = ReadLevel(ref bits);
            var tier = level >= Level4_0 ? bits.Bit() : 0;
            if (i == 0)
            {
                header.SequenceLevel = level;
                header.Tier = tier;
            }

            if (header.DecoderModelInfoPresent && bits.Flag())
            {
                header.DecoderModelPresentForPoint[i] = 1;
                bits.UnsignedLiteral(bufferDelayLength);
                bits.UnsignedLiteral(bufferDelayLength);
                bits.Bit();
            }

            if (displayModelInfoPresent && bits.Flag() && bits.Literal(4) + 1 > 10)
                throw new ImageDecodeException("An AV1 operating point delays more than 10 frames.");
        }
    }

    private static void ReadSequenceFlags(ref Av1HeaderBits bits, Av1SequenceHeader header)
    {
        header.WidthBits = bits.Literal(4) + 1;
        header.HeightBits = bits.Literal(4) + 1;
        header.MaxFrameWidth = bits.Literal(header.WidthBits) + 1;
        header.MaxFrameHeight = bits.Literal(header.HeightBits) + 1;
        header.FrameIdNumbersPresent = !header.ReducedStillPictureHeader && bits.Flag();
        if (header.FrameIdNumbersPresent)
        {
            header.DeltaFrameIdLength = bits.Literal(4) + 2;
            header.FrameIdLength = bits.Literal(3) + header.DeltaFrameIdLength + 1;
            if (header.FrameIdLength > 16)
                throw new ImageDecodeException("An AV1 frame id is longer than 16 bits.");
        }

        header.SuperblockSize = bits.Flag() ? 128 : 64;
        header.EnableFilterIntra = bits.Flag();
        header.EnableIntraEdgeFilter = bits.Flag();
        if (header.ReducedStillPictureHeader)
        {
            header.ForceScreenContentTools = 2;
            header.ForceIntegerMv = 2;
        }
        else
        {
            header.EnableInterIntraCompound = bits.Flag();
            header.EnableMaskedCompound = bits.Flag();
            header.EnableWarpedMotion = bits.Flag();
            header.EnableDualFilter = bits.Flag();
            header.EnableOrderHint = bits.Flag();
            header.EnableJointCompound = header.EnableOrderHint && bits.Flag();
            header.EnableRefFrameMvs = header.EnableOrderHint && bits.Flag();
            header.ForceScreenContentTools = bits.Flag() ? 2 : bits.Bit();
            header.ForceIntegerMv = header.ForceScreenContentTools > 0 ? bits.Flag() ? 2 : bits.Bit() : 2;
            header.OrderHintBits = header.EnableOrderHint ? bits.Literal(3) + 1 : 0;
        }

        header.EnableSuperres = bits.Flag();
        header.EnableCdef = bits.Flag();
        header.EnableRestoration = bits.Flag();
    }

    private static void ReadColorConfig(ref Av1HeaderBits bits, Av1SequenceHeader header)
    {
        var highBitDepth = bits.Flag();
        header.BitDepth = header.Profile == 2 && highBitDepth ? bits.Flag() ? 12 : 10 : highBitDepth ? 10 : 8;
        header.Monochrome = header.Profile != 1 && bits.Flag();
        if (bits.Flag())
        {
            header.ColorPrimaries = bits.Literal(8);
            header.TransferCharacteristics = bits.Literal(8);
            header.MatrixCoefficients = bits.Literal(8);
        }
        else
        {
            header.ColorPrimaries = CicpUnspecified;
            header.TransferCharacteristics = CicpUnspecified;
            header.MatrixCoefficients = CicpUnspecified;
        }

        if (header.Monochrome)
        {
            header.ColorRange = bits.Flag();
            header.SubsamplingX = 1;
            header.SubsamplingY = 1;
            return;
        }

        if (header is { ColorPrimaries: CicpPrimariesBt709, TransferCharacteristics: CicpTransferSrgb, MatrixCoefficients: CicpMatrixIdentity })
        {
            header.ColorRange = true;
            if (!(header.Profile == 1 || (header.Profile == 2 && header.BitDepth == 12)))
                throw new ImageDecodeException("The sRGB colour space is not allowed in this AV1 profile.");
        }
        else
        {
            header.ColorRange = bits.Flag();
            ReadSubsampling(ref bits, header);
            if (header.MatrixCoefficients == CicpMatrixIdentity && (header.SubsamplingX != 0 || header.SubsamplingY != 0))
                throw new ImageDecodeException("The identity matrix needs 4:4:4 sampling.");
            if (header.SubsamplingX != 0 && header.SubsamplingY != 0)
                header.ChromaSamplePosition = bits.Literal(2);
        }

        header.SeparateUvDeltaQ = bits.Flag();
    }

    private static void ReadSubsampling(ref Av1HeaderBits bits, Av1SequenceHeader header)
    {
        switch (header.Profile)
        {
            case 0:
                header.SubsamplingX = 1;
                header.SubsamplingY = 1;
                break;
            case 1:
                break;
            default:
                if (header.BitDepth == 12)
                {
                    header.SubsamplingX = bits.Bit();
                    header.SubsamplingY = header.SubsamplingX != 0 ? bits.Bit() : 0;
                }
                else
                    header.SubsamplingX = 1;

                break;
        }

        if (header is { SubsamplingX: 0, SubsamplingY: 1 })
            throw new ImageDecodeException("AV1 4:4:0 sampling is not supported.");
    }

    /// <summary>A <c>seq_level_idx</c>, refused when libaom leaves the level undefined.</summary>
    private static int ReadLevel(ref Av1HeaderBits bits)
    {
        var level = bits.Literal(5);
        var defined = level == 31 || (level < 20 && level is not (2 or 3 or 6 or 7 or 10 or 11));
        return defined ? level : throw new ImageDecodeException($"AV1 level index {level} is not defined.");
    }
}
