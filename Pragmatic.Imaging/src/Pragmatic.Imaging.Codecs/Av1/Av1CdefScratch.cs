using Pragmatic.Imaging.Codecs.Av1.Decoding;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     What the CDEF search measures and filters one superblock with: one per worker of its runner, so superblocks are
///     done at the same time (<see cref="Av1CdefSearch" />).
/// </summary>
internal sealed class Av1CdefScratch
{
    /// <summary>The superblock's plane and its context, as the kernel reads it.</summary>
    public short[] Window { get; } = new short[Av1CdefKernel.WindowLength];

    /// <summary>Each 8×8 block's direction, by row * 8 + column.</summary>
    public int[] Direction { get; } = new int[64];

    /// <summary>Each 8×8 block's variance, by row * 8 + column.</summary>
    public int[] Variance { get; } = new int[64];

    /// <summary>The superblock's 8×8 blocks that code coefficients, each as row * 8 + column.</summary>
    public int[] Blocks { get; } = new int[64];

    /// <summary>One block filtered, to measure it against the source.</summary>
    public byte[] Filtered { get; } = new byte[64];
}
