namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     A sequence header OBU (section 5.5): the fields a still picture's frames are read with. Field names follow
///     libaom's <c>SequenceHeader</c>, so the syntax dump and this type say the same thing.
/// </summary>
internal sealed class Av1SequenceHeader
{
    public int Profile { get; set; }
    public bool StillPicture { get; set; }
    public bool ReducedStillPictureHeader { get; set; }
    public bool TimingInfoPresent { get; set; }
    public bool DecoderModelInfoPresent { get; set; }
    public bool EqualPictureInterval { get; set; }
    public int BufferRemovalTimeLength { get; set; }
    public int FramePresentationTimeLength { get; set; }
    public int OperatingPoints { get; set; }
    public int[] OperatingPointIdc { get; } = new int[32];
    public int[] DecoderModelPresentForPoint { get; } = new int[32];
    public int SequenceLevel { get; set; }
    public int Tier { get; set; }
    public int WidthBits { get; set; }
    public int HeightBits { get; set; }
    public int MaxFrameWidth { get; set; }
    public int MaxFrameHeight { get; set; }
    public bool FrameIdNumbersPresent { get; set; }
    public int DeltaFrameIdLength { get; set; }
    public int FrameIdLength { get; set; }

    /// <summary>The superblock's side in pixels: 64 or 128.</summary>
    public int SuperblockSize { get; set; }

    public bool EnableFilterIntra { get; set; }
    public bool EnableIntraEdgeFilter { get; set; }
    public bool EnableInterIntraCompound { get; set; }
    public bool EnableMaskedCompound { get; set; }
    public bool EnableWarpedMotion { get; set; }
    public bool EnableDualFilter { get; set; }
    public bool EnableOrderHint { get; set; }
    public bool EnableJointCompound { get; set; }
    public bool EnableRefFrameMvs { get; set; }

    /// <summary>0, 1, or 2 for "the frame header selects".</summary>
    public int ForceScreenContentTools { get; set; }

    /// <summary>0, 1, or 2 for "the frame header selects".</summary>
    public int ForceIntegerMv { get; set; }

    public int OrderHintBits { get; set; }
    public bool EnableSuperres { get; set; }
    public bool EnableCdef { get; set; }
    public bool EnableRestoration { get; set; }
    public int BitDepth { get; set; }
    public bool Monochrome { get; set; }
    public int ColorPrimaries { get; set; }
    public int TransferCharacteristics { get; set; }
    public int MatrixCoefficients { get; set; }
    public bool ColorRange { get; set; }
    public int SubsamplingX { get; set; }
    public int SubsamplingY { get; set; }
    public int ChromaSamplePosition { get; set; }
    public bool SeparateUvDeltaQ { get; set; }
    public bool FilmGrainParamsPresent { get; set; }

    /// <summary>The planes the frames carry: 1 for monochrome, 3 otherwise.</summary>
    public int Planes => Monochrome ? 1 : 3;
}
