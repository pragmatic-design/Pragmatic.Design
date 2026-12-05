using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Avif;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Where a container keeps its EXIF block: a JPEG's first APP1 segment that starts <c>Exif\0\0</c>, a PNG's
///     <c>eXIf</c> chunk, a WebP's <c>EXIF</c> chunk (which some writers also start with <c>Exif\0\0</c>), an AVIF's
///     <c>Exif</c> item.
/// </summary>
internal static class EmbeddedExif
{
    private const byte App1 = 0xE1;
    private const uint Exif = 0x65584966; // "eXIf"

    /// <summary>The block's offset and length in <paramref name="file" />; a length of 0 when it carries none.</summary>
    public static (int Offset, int Length) Find(ReadOnlySpan<byte> file)
    {
        if (file.Length >= 3 && file[0] == 0xFF && file[1] == 0xD8 && file[2] == 0xFF)
            return Jpeg(file);
        if (file.Length >= PngChunks.SignatureLength && file[0] == 0x89 && file[1..].StartsWith("PNG"u8))
            return Png(file);
        if (file.Length >= 12 && file.StartsWith("RIFF"u8) && file.Slice(8, 4).SequenceEqual("WEBP"u8))
            return WebP(file);
        if (AvifContainer.IsAvif(file))
            return Avif(file);
        return (0, 0);
    }

    // An Exif item (ISO/IEC 23008-12, A.2.1): a 32-bit offset from after itself to the TIFF header, then the block. An
    // item in several extents is not one span of the file, and is left unread.
    private static (int, int) Avif(ReadOnlySpan<byte> file)
    {
        if (AvifContainer.MetadataItem(file, "Exif") is not { Extents: [var (offset, length)] })
            return (0, 0);
        if (length < 4)
            throw new ImageDecodeException("AVIF: the Exif item is shorter than its header.");
        var headerOffset = BinaryPrimitives.ReadUInt32BigEndian(file[offset..]);
        if (headerOffset > (uint)(length - 4))
            throw new ImageDecodeException("AVIF: the Exif item's TIFF header offset points past the item.");
        var start = offset + 4 + (int)headerOffset;
        return (start, offset + length - start);
    }

    private static (int, int) Jpeg(ReadOnlySpan<byte> jpeg)
    {
        foreach (var segment in JpegSegments.Read(jpeg, out _, prefixOnly: true))
        {
            if (segment.Marker == App1 && jpeg.Slice(segment.DataOffset, segment.DataLength).StartsWith(ExifTiff.ExifHeader))
                return (segment.DataOffset, segment.DataLength);
        }

        return (0, 0);
    }

    private static (int, int) Png(ReadOnlySpan<byte> png)
    {
        foreach (var chunk in PngChunks.Read(png))
        {
            if (chunk.Type == Exif)
                return (chunk.DataOffset, chunk.DataLength);
        }

        return (0, 0);
    }

    // RIFF: after the 12-byte header, chunks of a FourCC, a little-endian size, and the data padded to an even length.
    private static (int, int) WebP(ReadOnlySpan<byte> webp)
    {
        var at = 12;
        while (at <= webp.Length - 8)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(webp[(at + 4)..]);
            if (size > (uint)(webp.Length - at - 8))
                return (0, 0);
            if (webp.Slice(at, 4).SequenceEqual("EXIF"u8))
                return (at + 8, (int)size);
            at += 8 + (int)size + (int)(size & 1);
        }

        return (0, 0);
    }
}
