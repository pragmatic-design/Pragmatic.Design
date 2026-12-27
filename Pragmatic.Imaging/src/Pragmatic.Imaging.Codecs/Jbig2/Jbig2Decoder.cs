namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     Decodes a JBIG2 page (ITU-T T.88): generic regions, arithmetic or MMR, and refinement regions, combined into the
///     page. Symbol dictionaries, text regions, pattern dictionaries and halftone regions end in an
///     <see cref="ImageDecodeException" /> that names them.
/// </summary>
internal static class Jbig2Decoder
{
    /// <summary>The pixels a page or a region may have unless the caller says otherwise: 2^28, a 32 MiB bitmap.</summary>
    public const long DefaultMaxPixels = 1L << 28;

    /// <summary>
    ///     Decodes the page of an embedded stream, as PDF's JBIG2Decode holds one (T.88 Annex D.3): the segments of
    ///     <paramref name="globals" /> (the JBIG2Globals stream, or empty), then those of <paramref name="page" />. A page
    ///     or a region may have <paramref name="maxPixels" /> pixels, and the regions together eight times as many;
    ///     <paramref name="checkpoint" /> runs after each row decoded, and may throw to stop the decoding.
    /// </summary>
    /// <exception cref="ImageDecodeException">The data is not a page this decoder reads, or is past the limit.</exception>
    public static Jbig2Bitmap DecodeEmbedded(ReadOnlyMemory<byte> page, ReadOnlyMemory<byte> globals, long maxPixels = DefaultMaxPixels,
        Action? checkpoint = null)
    {
        var segments = Jbig2SegmentReader.Sequential(globals);
        segments.AddRange(Jbig2SegmentReader.Sequential(page));
        return new Jbig2PageDecoder(new Jbig2Budget(maxPixels, checkpoint)).Decode(segments);
    }

    /// <summary>
    ///     Decodes the first page of a JBIG2 file (T.88 Annex D.4), in sequential or random-access organisation, within
    ///     the limits <see cref="DecodeEmbedded" /> has.
    /// </summary>
    /// <exception cref="ImageDecodeException">The data is not a page this decoder reads, or is past the limit.</exception>
    public static Jbig2Bitmap DecodeFile(ReadOnlyMemory<byte> file, long maxPixels = DefaultMaxPixels, Action? checkpoint = null) =>
        new Jbig2PageDecoder(new Jbig2Budget(maxPixels, checkpoint)).Decode(Jbig2SegmentReader.File(file));
}
