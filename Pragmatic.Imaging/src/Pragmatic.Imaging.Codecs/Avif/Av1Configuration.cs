namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     The <c>av1C</c> property, the AV1 codec configuration record (AV1 Codec ISO Media File Format Binding, 2.3): the
///     fields of the sequence header a reader needs before it decodes, and the configuration OBUs, usually the sequence
///     header itself.
/// </summary>
internal sealed record Av1Configuration(
    int SeqProfile,
    int SeqLevelIdx0,
    bool SeqTier0,
    bool HighBitDepth,
    bool TwelveBit,
    bool Monochrome,
    bool ChromaSubsamplingX,
    bool ChromaSubsamplingY,
    int ChromaSamplePosition,
    int? InitialPresentationDelayMinusOne,
    byte[] ConfigObus)
{
    /// <summary>The record's fixed part: marker and version, then three bytes of fields.</summary>
    public const int FixedLength = 4;

    /// <summary>8, 10 or 12, as the two bit-depth flags give it.</summary>
    public int BitDepth => TwelveBit ? 12 : HighBitDepth ? 10 : 8;

    public static Av1Configuration Read(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < FixedLength)
            throw new ImageDecodeException("AVIF: the av1C property is truncated.");
        // marker (1), version (7): the marker is 1 and the only version is 1.
        if (payload[0] != 0x81)
            throw new ImageDecodeException($"AVIF: an av1C property of version {payload[0] & 0x7F}; the reader knows version 1.");
        var b1 = payload[1];
        var b2 = payload[2];
        var b3 = payload[3];
        return new Av1Configuration(
            b1 >> 5,
            b1 & 0x1F,
            (b2 & 0x80) != 0,
            (b2 & 0x40) != 0,
            (b2 & 0x20) != 0,
            (b2 & 0x10) != 0,
            (b2 & 0x08) != 0,
            (b2 & 0x04) != 0,
            b2 & 0x03,
            (b3 & 0x10) != 0 ? b3 & 0x0F : null,
            payload[FixedLength..].ToArray());
    }

    public void WriteTo(Span<byte> destination)
    {
        destination[0] = 0x81;
        destination[1] = (byte)((SeqProfile << 5) | (SeqLevelIdx0 & 0x1F));
        destination[2] = (byte)((SeqTier0 ? 0x80 : 0) | (HighBitDepth ? 0x40 : 0) | (TwelveBit ? 0x20 : 0) | (Monochrome ? 0x10 : 0)
            | (ChromaSubsamplingX ? 0x08 : 0) | (ChromaSubsamplingY ? 0x04 : 0) | (ChromaSamplePosition & 0x03));
        destination[3] = InitialPresentationDelayMinusOne is { } delay ? (byte)(0x10 | (delay & 0x0F)) : (byte)0;
        ConfigObus.CopyTo(destination[FixedLength..]);
    }

    public int Length => FixedLength + ConfigObus.Length;
}
