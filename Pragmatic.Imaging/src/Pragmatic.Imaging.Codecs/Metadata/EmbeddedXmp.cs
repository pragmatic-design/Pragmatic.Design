using System.Buffers.Binary;
using System.IO.Compression;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Where a container keeps its XMP packet: a JPEG's APP1 segment that starts with the XMP namespace, and the extended
///     packet's APP1 segments; a PNG's <c>iTXt</c> chunk with the keyword <c>XML:com.adobe.xmp</c>, compressed or not; a
///     WebP's <c>XMP </c> chunk; a TIFF's tag 700 in IFD0.
/// </summary>
internal static class EmbeddedXmp
{
    private const byte App1 = 0xE1;
    private const uint InternationalText = 0x69545874; // "iTXt"
    private const ushort TiffXmpTag = 0x02BC;

    private static ReadOnlySpan<byte> MainHeader => "http://ns.adobe.com/xap/1.0/\0"u8;

    private static ReadOnlySpan<byte> ExtendedHeader => "http://ns.adobe.com/xmp/extension/\0"u8;

    private static ReadOnlySpan<byte> PngKeyword => "XML:com.adobe.xmp\0"u8;

    /// <summary>The main packet, or null; and a JPEG's extended-packet segments, which the main packet's GUID selects.</summary>
    public static (byte[]? Main, List<ExtendedPart> Extended) Find(ReadOnlySpan<byte> file, MetadataLimits limits)
    {
        if (file.Length >= 3 && file[0] == 0xFF && file[1] == 0xD8 && file[2] == 0xFF)
            return Jpeg(file);
        if (file.Length >= PngChunks.SignatureLength && file[0] == 0x89 && file[1..].StartsWith("PNG"u8))
            return (Png(file, limits), []);
        if (file.Length >= 12 && file.StartsWith("RIFF"u8) && file.Slice(8, 4).SequenceEqual("WEBP"u8))
            return (WebP(file), []);
        if (file.Length >= 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8)))
            return (ExifReader.FromImage(file, limits)?.Find(ExifIfd.Image, TiffXmpTag)?.Value.ToArray(), []);
        return (null, []);
    }

    /// <summary>
    ///     The extended packet: the parts whose GUID is <paramref name="guid" />, each copied at its offset into a packet of
    ///     the length they declare. Null when no part has the GUID, when they disagree on the length, or leave a gap: a
    ///     damaged extension is left out and the main packet read alone.
    /// </summary>
    public static byte[]? Assemble(List<ExtendedPart> parts, string guid, MetadataLimits limits)
    {
        var mine = parts.Where(p => p.Guid == guid).ToList();
        if (mine.Count == 0)
            return null;
        var length = mine[0].FullLength;
        if (length > (uint)limits.MaximumXmpBytes)
            throw new MetadataException($"The extended XMP packet declares {length} bytes; the limit is {limits.MaximumXmpBytes}.", MetadataError.TooLarge);
        if (mine.Any(p => p.FullLength != length))
            return null;

        var packet = new byte[length];
        var covered = new bool[length];
        foreach (var part in mine)
        {
            if (part.Offset > length || part.Data.Length > length - part.Offset)
                return null;
            part.Data.CopyTo(packet, (int)part.Offset);
            Array.Fill(covered, true, (int)part.Offset, part.Data.Length);
        }

        return Array.IndexOf(covered, false) < 0 ? packet : null;
    }

    private static (byte[]?, List<ExtendedPart>) Jpeg(ReadOnlySpan<byte> jpeg)
    {
        byte[]? main = null;
        var extended = new List<ExtendedPart>();
        foreach (var segment in JpegSegments.Read(jpeg, out _, prefixOnly: true))
        {
            if (segment.Marker != App1)
                continue;
            var data = jpeg.Slice(segment.DataOffset, segment.DataLength);
            if (main is null && data.StartsWith(MainHeader))
            {
                main = data[MainHeader.Length..].ToArray();
            }
            else if (data.StartsWith(ExtendedHeader) && data.Length >= ExtendedHeader.Length + 40)
            {
                var part = data[ExtendedHeader.Length..];
                extended.Add(new ExtendedPart(
                    System.Text.Encoding.ASCII.GetString(part[..32]),
                    BinaryPrimitives.ReadUInt32BigEndian(part[32..]),
                    BinaryPrimitives.ReadUInt32BigEndian(part[36..]),
                    part[40..].ToArray()));
            }
        }

        return (main, extended);
    }

    // iTXt: keyword\0, compression flag, compression method, language\0, translated keyword\0, text.
    private static byte[]? Png(ReadOnlySpan<byte> png, MetadataLimits limits)
    {
        foreach (var chunk in PngChunks.Read(png))
        {
            if (chunk.Type != InternationalText)
                continue;
            var data = png.Slice(chunk.DataOffset, chunk.DataLength);
            if (!data.StartsWith(PngKeyword) || data.Length < PngKeyword.Length + 2)
                continue;
            var compressed = data[PngKeyword.Length] == 1;
            var rest = data[(PngKeyword.Length + 2)..];
            for (var skip = 0; skip < 2; skip++)
            {
                var nul = rest.IndexOf((byte)0);
                if (nul < 0)
                    return null;
                rest = rest[(nul + 1)..];
            }

            return compressed ? Inflate(rest, limits) : rest.ToArray();
        }

        return null;
    }

    private static byte[] Inflate(ReadOnlySpan<byte> zlib, MetadataLimits limits)
    {
        using var input = new MemoryStream(zlib.ToArray());
        using var inflater = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        try
        {
            int read;
            while ((read = inflater.Read(buffer)) > 0)
            {
                if (output.Length + read > limits.MaximumXmpBytes)
                    throw new MetadataException($"The compressed XMP packet inflates past {limits.MaximumXmpBytes} bytes.", MetadataError.TooLarge);
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException e)
        {
            throw new MetadataException($"The compressed XMP packet does not inflate: {e.Message}", MetadataError.Malformed);
        }

        return output.ToArray();
    }

    private static byte[]? WebP(ReadOnlySpan<byte> webp)
    {
        var at = 12;
        while (at <= webp.Length - 8)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(webp[(at + 4)..]);
            if (size > (uint)(webp.Length - at - 8))
                return null;
            if (webp.Slice(at, 4).SequenceEqual("XMP "u8))
                return webp.Slice(at + 8, (int)size).ToArray();
            at += 8 + (int)size + (int)(size & 1);
        }

        return null;
    }

    /// <summary>One APP1 segment of an extended packet: its GUID, the packet's full length, where this part goes, and its bytes.</summary>
    internal sealed record ExtendedPart(string Guid, uint FullLength, uint Offset, byte[] Data);
}
