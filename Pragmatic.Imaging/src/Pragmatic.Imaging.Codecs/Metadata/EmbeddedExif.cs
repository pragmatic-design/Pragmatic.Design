using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Where a container keeps its EXIF block: a JPEG's first APP1 segment that starts <c>Exif\0\0</c>, a PNG's
///     <c>eXIf</c> chunk, a WebP's <c>EXIF</c> chunk (which some writers also start with <c>Exif\0\0</c>).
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
        return (0, 0);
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
