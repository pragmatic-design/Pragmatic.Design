namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     What the OBUs of one still picture carry: its sequence header, its key frame's header, and where each tile's
///     entropy-coded bytes are in the buffer the OBUs were read from.
/// </summary>
internal sealed class Av1Obus(Av1SequenceHeader sequence, Av1FrameHeader frame, Range[] tiles)
{
    public Av1SequenceHeader Sequence { get; } = sequence;
    public Av1FrameHeader Frame { get; } = frame;

    /// <summary>The bytes of each tile, in raster order of the tile grid.</summary>
    public Range[] Tiles { get; } = tiles;
}
