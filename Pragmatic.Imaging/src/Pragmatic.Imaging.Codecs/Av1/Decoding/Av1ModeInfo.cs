namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     What a block of a key frame codes about itself: libaom's <c>MB_MODE_INFO</c>, the intra and intra block copy
///     part. Every 4x4 unit the block covers points at the same instance.
/// </summary>
internal sealed class Av1ModeInfo
{
    public const int UvCfl = 13;

    public int BlockSize { get; set; }
    public int Partition { get; set; }
    public bool Skip { get; set; }
    public int SegmentId { get; set; }
    public int CurrentQIndex { get; set; }
    public bool UseIntrabc { get; set; }

    /// <summary>The luma prediction mode, DC (0) to PAETH (12).</summary>
    public int Mode { get; set; }

    /// <summary>The chroma prediction mode; <see cref="UvCfl" /> is chroma from luma.</summary>
    public int UvMode { get; set; }

    public int AngleDeltaY { get; set; }
    public int AngleDeltaUv { get; set; }
    public int CflAlphaIndex { get; set; }
    public int CflAlphaSigns { get; set; }

    /// <summary>The luma palette's size, zero without one.</summary>
    public int PaletteSizeY { get; set; }

    public int PaletteSizeUv { get; set; }

    /// <summary>libaom's <c>palette_colors</c>: Y from 0, U from 8, V from 16.</summary>
    public ushort[] PaletteColors { get; } = new ushort[24];

    public bool UseFilterIntra { get; set; }
    public int FilterIntraMode { get; set; }
    public int TxSize { get; set; }

    /// <summary>libaom's <c>inter_tx_size</c>: an intra block copy block's transform sizes by 16x16 unit.</summary>
    public byte[] InterTxSize { get; } = new byte[16];

    /// <summary>The intra block copy vector, in eighths of a pixel.</summary>
    public int MvRow { get; set; }

    public int MvCol { get; set; }

    /// <summary>The loop filter deltas in force for the block, by <c>delta_lf_id_lut</c> index, when they are per plane.</summary>
    public int[] DeltaLf { get; } = new int[4];

    /// <summary>The loop filter delta in force for the block, when one moves every level.</summary>
    public int DeltaLfFromBase { get; set; }

    /// <summary>
    ///     The CDEF strength index of the 64x64 unit whose top left 4x4 this block covers, -1 until the unit's first block
    ///     with coefficients reads it.
    /// </summary>
    public int CdefStrength { get; set; } = -1;

    /// <summary><c>get_uv_mode</c>: the prediction a chroma mode stands for, CFL standing for DC.</summary>
    public int UvAsYMode => UvMode == UvCfl ? 0 : UvMode;
}
