namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     The uncompressed header of a key frame (section 5.9), with the values libaom derives from it while reading: the
///     tile layout, each segment's quantizer, losslessness. Names follow libaom's <c>AV1_COMMON</c>.
/// </summary>
internal sealed class Av1FrameHeader
{
    public const int SegmentLevelAltQ = 0;
    public const int SegmentLevelReferenceFrame = 5;
    public const int SegmentLevelSkip = 6;

    public int FrameType { get; set; }
    public bool ShowFrame { get; set; }
    public bool ShowableFrame { get; set; }
    public bool ErrorResilientMode { get; set; }
    public bool DisableCdfUpdate { get; set; }
    public bool AllowScreenContentTools { get; set; }
    public bool ForceIntegerMv { get; set; }
    public int OrderHint { get; set; }

    /// <summary>7 (<c>PRIMARY_REF_NONE</c>): a key frame starts from the default contexts.</summary>
    public int PrimaryRefFrame { get; set; } = 7;

    public int RefreshFrameFlags { get; set; }

    /// <summary>The coded width, after superres has narrowed it.</summary>
    public int Width { get; set; }

    public int Height { get; set; }
    public int UpscaledWidth { get; set; }
    public int SuperresDenominator { get; set; } = 8;
    public int RenderWidth { get; set; }
    public int RenderHeight { get; set; }
    public bool AllowIntrabc { get; set; }
    public bool DisableFrameEndUpdateCdf { get; set; }

    /// <summary>The width in 4x4 units, of the width aligned to 8 as libaom's decoder aligns it.</summary>
    public int MiCols => ((Width + 7) & ~7) >> 2;

    public int MiRows => ((Height + 7) & ~7) >> 2;

    public bool SuperresScaled => Width != UpscaledWidth;

    public bool UniformTileSpacing { get; set; }
    public int TileCols { get; set; }
    public int TileRows { get; set; }
    public int TileColsLog2 { get; set; }
    public int TileRowsLog2 { get; set; }

    /// <summary>The first superblock column of each tile column, and one past the last.</summary>
    public int[] TileColStarts { get; } = new int[65];

    public int[] TileRowStarts { get; } = new int[65];
    public int ContextUpdateTileId { get; set; }
    public int TileSizeBytes { get; set; } = 4;

    public int BaseQIndex { get; set; }
    public int DeltaQYDc { get; set; }
    public int DeltaQUDc { get; set; }
    public int DeltaQUAc { get; set; }
    public int DeltaQVDc { get; set; }
    public int DeltaQVAc { get; set; }
    public bool UsingQmatrix { get; set; }
    public int QmLevelY { get; set; }
    public int QmLevelU { get; set; }
    public int QmLevelV { get; set; }

    public bool SegmentationEnabled { get; set; }
    public bool SegmentationUpdateMap { get; set; }
    public bool SegmentationTemporalUpdate { get; set; }
    public bool SegmentationUpdateData { get; set; }
    public int[] SegmentFeatureMask { get; } = new int[8];
    public int[,] SegmentFeatureData { get; } = new int[8, 8];

    /// <summary>Whether the segment id is read before <c>skip</c>: a reference or skip feature is in use.</summary>
    public bool SegmentIdPreSkip { get; set; }

    public int LastActiveSegmentId { get; set; }

    public bool DeltaQPresent { get; set; }
    public int DeltaQRes { get; set; } = 1;
    public bool DeltaLfPresent { get; set; }
    public int DeltaLfRes { get; set; } = 1;
    public bool DeltaLfMulti { get; set; }

    /// <summary>Each segment's quantizer index, the base one moved by its alt-q feature.</summary>
    public int[] SegmentQIndex { get; } = new int[8];

    public bool[] SegmentLossless { get; } = new bool[8];
    public bool CodedLossless { get; set; }
    public bool AllLossless { get; set; }

    public int[] LoopFilterLevel { get; } = new int[2];
    public int LoopFilterLevelU { get; set; }
    public int LoopFilterLevelV { get; set; }
    public int LoopFilterSharpness { get; set; }
    public bool LoopFilterDeltaEnabled { get; set; }
    public bool LoopFilterDeltaUpdate { get; set; }
    public int[] LoopFilterRefDeltas { get; } = [1, 0, 0, 0, -1, 0, -1, -1];
    public int[] LoopFilterModeDeltas { get; } = new int[2];

    public int CdefDamping { get; set; }
    public int CdefBits { get; set; }
    public int[] CdefStrengths { get; } = new int[8];
    public int[] CdefUvStrengths { get; } = new int[8];

    /// <summary>Per plane: 0 none, 1 Wiener, 2 self-guided, 3 switchable.</summary>
    public int[] RestorationType { get; } = new int[3];

    public int[] RestorationUnitSize { get; } = [256, 256, 256];

    /// <summary>0 only 4x4, 1 largest, 2 select.</summary>
    public int TxMode { get; set; }

    public bool ReducedTxSet { get; set; }
    public Av1FilmGrain FilmGrain { get; } = new();

    /// <summary>Whether <paramref name="feature" /> is enabled on <paramref name="segment" />.</summary>
    public bool SegmentFeatureActive(int segment, int feature) =>
        SegmentationEnabled && (SegmentFeatureMask[segment] & (1 << feature)) != 0;
}
