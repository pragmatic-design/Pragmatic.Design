using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Copies a JPEG or a PNG with its EXIF block replaced, and, for a strip, without the metadata not kept. The pixels are
///     never decoded: a JPEG's entropy-coded data and every segment kept come out byte for byte.
/// </summary>
/// <remarks>
///     The new EXIF block goes where the first one was; without one, after a JPEG's leading JFIF segment (else right after
///     SOI), or after a PNG's IHDR. An empty block writes none.
/// </remarks>
internal static class MetadataRewriter
{
    // A segment's length field counts itself and is 16 bits, and "Exif\0\0" comes before the TIFF structure.
    public const int MaximumJpegBlock = ushort.MaxValue - 2 - 6;

    private const byte App0 = 0xE0, App2 = 0xE2, App13 = 0xED, App14 = 0xEE, Comment = 0xFE;
    private const uint Text = 0x74455874, CompressedText = 0x7A545874, InternationalText = 0x69545874, Time = 0x74494D45;

    private static ReadOnlySpan<byte> IccHeader => "ICC_PROFILE\0"u8;

    private static ReadOnlySpan<byte> XmpKeyword => "XML:com.adobe.xmp\0"u8;

    /// <summary>The JPEG with <paramref name="exif" /> as its EXIF; with <paramref name="strip" />, only what it keeps of the rest.</summary>
    public static byte[] Jpeg(ReadOnlySpan<byte> jpeg, ReadOnlySpan<byte> exif, KeptMetadata? strip)
    {
        if (exif.Length > MaximumJpegBlock)
            throw new MetadataException($"The EXIF block is {exif.Length} bytes; a JPEG segment holds {MaximumJpegBlock}.", MetadataError.TooLarge);

        var segments = JpegSegments.Read(jpeg, out _);
        var first = -1;
        for (var i = 0; i < segments.Count && first < 0; i++)
        {
            if (IsExif(jpeg, segments[i]))
                first = i;
        }

        // Insert before segment `insertAt`: the first EXIF's place, else after a leading JFIF APP0, else after SOI.
        var insertAt = first >= 0 ? first : segments.Count > 0 && segments[0].Marker == App0 ? 1 : 0;

        using var output = new MemoryStream(jpeg.Length + exif.Length + 10);
        output.Write(jpeg[..2]);
        var copied = 2;
        for (var i = 0; i <= segments.Count; i++)
        {
            if (i == insertAt && !exif.IsEmpty)
                WriteExifSegment(output, exif);
            if (i == segments.Count)
                break;

            var segment = segments[i];
            var end = segment.Offset + segment.Length;
            // Fill bytes before a segment go with it, kept or dropped.
            if (!IsExif(jpeg, segment) && (strip is not { } keep || Keeps(jpeg, segment, keep)))
                output.Write(jpeg[copied..end]);
            copied = end;
        }

        output.Write(jpeg[copied..]);
        var rewritten = output.ToArray();
        MultiPictureIndex.Follow(jpeg, rewritten);
        AfcpTrailer.Follow(jpeg, rewritten);
        return rewritten;
    }

    /// <summary>The PNG with <paramref name="exif" /> as its eXIf; with <paramref name="strip" />, only what it keeps of the rest.</summary>
    public static byte[] Png(ReadOnlySpan<byte> png, ReadOnlySpan<byte> exif, KeptMetadata? strip)
    {
        var chunks = PngChunks.Read(png);
        if (chunks.Count == 0 || chunks[0].Type != PngChunk.Ihdr)
            throw new ImageDecodeException("PNG does not start with IHDR.");
        var first = chunks.FindIndex(c => c.Type == PngChunks.Exif);
        var insertAt = first >= 0 ? first : 1;

        using var output = new MemoryStream(png.Length + exif.Length + 12);
        output.Write(png[..PngChunks.SignatureLength]);
        for (var i = 0; i < chunks.Count; i++)
        {
            if (i == insertAt && !exif.IsEmpty)
                PngChunkWriter.Write(output, PngChunks.Exif, exif);
            var chunk = chunks[i];
            if (chunk.Type != PngChunks.Exif && (strip is not { } keep || Keeps(png, chunk, keep)))
                output.Write(png.Slice(chunk.DataOffset - 8, chunk.DataLength + 12));
        }

        return output.ToArray();
    }

    private static bool IsExif(ReadOnlySpan<byte> jpeg, JpegSegment segment) =>
        segment.Marker == JpegSegments.App1 && jpeg.Slice(segment.DataOffset, segment.DataLength).StartsWith(ExifTiff.ExifHeader);

    private static bool Keeps(ReadOnlySpan<byte> jpeg, JpegSegment segment, KeptMetadata keep)
    {
        var data = jpeg.Slice(segment.DataOffset, segment.DataLength);
        return segment.Marker switch
        {
            App0 or App14 => true, // JFIF, and Adobe's colour transform: the decoder reads both
            App2 when data.StartsWith(IccHeader) => keep.HasFlag(KeptMetadata.ColourProfile),
            App13 => keep.HasFlag(KeptMetadata.Iptc),
            Comment => keep.HasFlag(KeptMetadata.Comments),
            >= App0 and <= 0xEF => false, // XMP, multi-picture indexes, makers' own segments
            _ => true, // tables, frame headers, restart interval: the image itself
        };
    }

    private static bool Keeps(ReadOnlySpan<byte> png, PngChunk chunk, KeptMetadata keep) => chunk.Type switch
    {
        PngChunk.Iccp => keep.HasFlag(KeptMetadata.ColourProfile),
        InternationalText when png.Slice(chunk.DataOffset, chunk.DataLength).StartsWith(XmpKeyword) => false,
        Text or CompressedText or InternationalText => keep.HasFlag(KeptMetadata.Comments),
        Time => false,
        _ => true,
    };

    private static void WriteExifSegment(Stream output, ReadOnlySpan<byte> tiff)
    {
        Span<byte> header = stackalloc byte[4];
        header[0] = 0xFF;
        header[1] = JpegSegments.App1;
        BinaryPrimitives.WriteUInt16BigEndian(header[2..], (ushort)(2 + ExifTiff.ExifHeader.Length + tiff.Length));
        output.Write(header);
        output.Write(ExifTiff.ExifHeader);
        output.Write(tiff);
    }
}
