namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     What coding a square region changes, copied aside so the rate-distortion search can try a choice and take it back:
///     the reconstruction of the three planes, the coefficient contexts above and to the left, and the 8×8 block maps.
///     Sized for a 64×64 region.
/// </summary>
internal sealed class Av1BlockState
{
    public byte[] Y { get; } = new byte[64 * 64];

    public byte[] U { get; } = new byte[32 * 32];

    public byte[] V { get; } = new byte[32 * 32];

    /// <summary>Per plane, the contexts of the region's 4×4 columns: 16 for luma, 8 for each chroma plane.</summary>
    public byte[][] Above { get; } = [new byte[16], new byte[8], new byte[8]];

    /// <summary>Per plane, the contexts of the region's 4×4 rows.</summary>
    public byte[][] Left { get; } = [new byte[16], new byte[8], new byte[8]];

    public byte[] Modes { get; } = new byte[64];

    public bool[] Skips { get; } = new bool[64];

    public byte[] Sizes { get; } = new byte[64];

    public byte[] TxTypes { get; } = new byte[64];

    public byte[] TxSizes { get; } = new byte[64];

    public byte[] UvModes { get; } = new byte[64];

    public byte[] Segments { get; } = new byte[64];
}
