using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     Decodes a JBIG2 page (ITU-T T.88): generic regions, arithmetic or MMR, refinement regions, text regions drawn
///     from symbol dictionaries, and halftone regions drawn from pattern dictionaries, combined into the page.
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
    ///     The size the first page information segment of <paramref name="globals" />, then <paramref name="page" />,
    ///     declares, before anything is decoded; a height of <see cref="uint.MaxValue" /> is a striped page of a height
    ///     still unknown (T.88 7.4.8.2). Null when there is none.
    /// </summary>
    /// <exception cref="ImageDecodeException">The segment headers cannot be read.</exception>
    public static (uint Width, uint Height)? PageSize(ReadOnlyMemory<byte> page, ReadOnlyMemory<byte> globals)
    {
        foreach (var data in new[] { globals, page })
        {
            foreach (var segment in Jbig2SegmentReader.Sequential(data))
            {
                if (segment.Type == Jbig2Segment.PageInformation && segment.Data.Length >= 8)
                {
                    var span = segment.Data.Span;
                    return (BinaryPrimitives.ReadUInt32BigEndian(span), BinaryPrimitives.ReadUInt32BigEndian(span[4..]));
                }
            }
        }

        return null;
    }

    /// <summary>
    ///     Decodes the first page of a JBIG2 file (T.88 Annex D.4), in sequential or random-access organisation, within
    ///     the limits <see cref="DecodeEmbedded" /> has.
    /// </summary>
    /// <exception cref="ImageDecodeException">The data is not a page this decoder reads, or is past the limit.</exception>
    public static Jbig2Bitmap DecodeFile(ReadOnlyMemory<byte> file, long maxPixels = DefaultMaxPixels, Action? checkpoint = null) =>
        new Jbig2PageDecoder(new Jbig2Budget(maxPixels, checkpoint)).Decode(Jbig2SegmentReader.File(file));
}
