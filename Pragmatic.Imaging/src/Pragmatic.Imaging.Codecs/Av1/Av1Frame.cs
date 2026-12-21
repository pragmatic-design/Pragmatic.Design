using System.Buffers;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     What the tiles of one key frame share: the source, the reconstruction, the quantizer and its segments, and the
///     block maps per 8×8 block, row-major, that say which block covers it (its prediction, skip flag, size — 0 for 8×8,
///     1 for 16×16, 2 for 32×32 — luma transform type and size, chroma prediction and segment). Each tile writes only its own region of them and reads only
///     inside itself, so tiles coded at the same time never touch the same element.
/// </summary>
internal sealed class Av1Frame
{
    public Av1Planes Source { get; private set; } = null!;

    public Av1Planes Recon { get; private set; } = null!;

    public int BaseQIndex { get; private set; }

    public int DcStep { get; private set; }

    public int AcStep { get; private set; }

    /// <summary>What one bit is worth in squared error, for every rate-distortion choice.</summary>
    public double Lambda { get; private set; }

    public int MiCols { get; private set; }

    public int MiRows { get; private set; }

    public int BlockCols { get; private set; }

    public byte[] Modes { get; private set; } = [];

    public bool[] Skips { get; private set; } = [];

    public byte[] Sizes { get; private set; } = [];

    public byte[] TxTypes { get; private set; } = [];

    /// <summary>The luma transform's width, as the log2 of its 4×4 units: 0 for 4×4 to 3 for 32×32.</summary>
    public byte[] TxSizes { get; private set; } = [];

    public byte[] UvModes { get; private set; } = [];

    /// <summary>The segment each block was coded in, as a decoder reads it: a skipped block takes the predicted one.</summary>
    public byte[] Segments { get; private set; } = [];

    /// <summary>The segments and their quantizers.</summary>
    public Av1Segmentation Segmentation { get; } = new();

    /// <summary>
    ///     Takes the maps for <paramref name="source" /> from the shared pool, until <see cref="Release" />, and plans the
    ///     segments for <paramref name="qIndex" />, which moves the frame's base quantizer.
    /// </summary>
    public void Rent(Av1Planes source, Av1Planes recon, int qIndex, double lambdaScale)
    {
        Source = source;
        Recon = recon;
        Segmentation.Plan(source, qIndex);
        BaseQIndex = Segmentation.BaseQIndex;
        DcStep = Av1Quantizer.DcStep(BaseQIndex);
        AcStep = Av1Quantizer.AcStep(BaseQIndex);
        Lambda = lambdaScale * AcStep * AcStep;
        MiCols = source.LumaWidth >> 2;
        MiRows = source.LumaHeight >> 2;
        BlockCols = source.LumaWidth >> 3;
        var blocks = BlockCols * (source.LumaHeight >> 3);
        Modes = ArrayPool<byte>.Shared.Rent(blocks);
        Skips = ArrayPool<bool>.Shared.Rent(blocks);
        Sizes = ArrayPool<byte>.Shared.Rent(blocks);
        TxTypes = ArrayPool<byte>.Shared.Rent(blocks);
        TxSizes = ArrayPool<byte>.Shared.Rent(blocks);
        UvModes = ArrayPool<byte>.Shared.Rent(blocks);
        Segments = ArrayPool<byte>.Shared.Rent(blocks);
    }

    /// <summary>Gives the maps back to the pool.</summary>
    public void Release()
    {
        Return(Modes);
        Return(Sizes);
        Return(TxTypes);
        Return(TxSizes);
        Return(UvModes);
        Return(Segments);
        Segmentation.Release();
        if (Skips.Length > 0)
            ArrayPool<bool>.Shared.Return(Skips);
        Modes = [];
        Skips = [];
        Sizes = [];
        TxTypes = [];
        TxSizes = [];
        UvModes = [];
        Segments = [];
        Source = null!;
        Recon = null!;
    }

    private static void Return(byte[] map)
    {
        if (map.Length > 0)
            ArrayPool<byte>.Shared.Return(map);
    }
}
