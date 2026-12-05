using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Copies a JPEG or a PNG with its XMP packet replaced, never decoding the pixels: every other segment or chunk comes out
///     byte for byte.
/// </summary>
/// <remarks>
///     The packet goes where the first one was; without one, after a JPEG's EXIF segment, else its leading JFIF segment,
///     else right after SOI, and after a PNG's IHDR. A JPEG's extended packet is kept as it was unless one is given, which
///     then replaces every extension segment (XMP Specification Part 3, §1.1.3.1).
/// </remarks>
internal static class XmpRewriter
{
    // A segment's length field counts itself and is 16 bits, and the namespace header comes before the packet.
    public const int MaximumJpegPacket = ushort.MaxValue - 2 - 29;

    // The part of the extended packet each segment carries: what fits after the header, the GUID, the length and offset.
    private const int ExtendedPartBytes = 65000;

    private const byte App0 = 0xE0;
    private const uint InternationalText = 0x69545874; // "iTXt"

    private static ReadOnlySpan<byte> MainHeader => "http://ns.adobe.com/xap/1.0/\0"u8;

    private static ReadOnlySpan<byte> ExtendedHeader => "http://ns.adobe.com/xmp/extension/\0"u8;

    private static ReadOnlySpan<byte> PngKeyword => "XML:com.adobe.xmp\0"u8;

    /// <summary>The name of an extended packet: its MD5 digest as 32 upper-case hexadecimal digits.</summary>
    // MD5 is what the XMP specification names the extension by; nothing here relies on it resisting collisions.
    public static string Guid(ReadOnlySpan<byte> extended) => Convert.ToHexString(MD5.HashData(extended));

    /// <summary>
    ///     The JPEG with <paramref name="packet" /> as its XMP, or none when it is empty; with <paramref name="extended" />,
    ///     that extended packet in place of the one it had (an empty one removes it).
    /// </summary>
    /// <exception cref="MetadataException">The packet is larger than a JPEG segment holds.</exception>
    public static byte[] Jpeg(ReadOnlySpan<byte> jpeg, ReadOnlySpan<byte> packet, byte[]? extended)
    {
        if (packet.Length > MaximumJpegPacket)
            throw new MetadataException($"The XMP packet is {packet.Length} bytes; a JPEG segment holds {MaximumJpegPacket}.", MetadataError.TooLarge);

        var segments = JpegSegments.Read(jpeg, out _);
        var main = First(jpeg, segments, MainHeader);
        var exif = First(jpeg, segments, ExifTiff.ExifHeader);
        // Insert before segment `insertAt`: the old packet's place, else after the EXIF, else after a leading JFIF APP0.
        var insertAt = main >= 0 ? main : exif >= 0 ? exif + 1 : segments.Count > 0 && segments[0].Marker == App0 ? 1 : 0;

        using var output = new MemoryStream(jpeg.Length + packet.Length + (extended?.Length ?? 0) + 64);
        output.Write(jpeg[..2]);
        var copied = 2;
        for (var i = 0; i <= segments.Count; i++)
        {
            if (i == insertAt && !packet.IsEmpty)
            {
                WriteSegment(output, MainHeader, packet);
                if (extended is { Length: > 0 })
                    WriteExtension(output, extended);
            }

            if (i == segments.Count)
                break;

            var segment = segments[i];
            var end = segment.Offset + segment.Length;
            // Fill bytes before a segment go with it, kept or dropped.
            var replaced = IsApp1(jpeg, segment, MainHeader) || (extended is not null && IsApp1(jpeg, segment, ExtendedHeader));
            if (!replaced)
                output.Write(jpeg[copied..end]);
            copied = end;
        }

        output.Write(jpeg[copied..]);
        var rewritten = output.ToArray();
        MultiPictureIndex.Follow(jpeg, rewritten);
        AfcpTrailer.Follow(jpeg, rewritten);
        return rewritten;
    }

    /// <summary>The PNG with <paramref name="packet" /> as its XMP <c>iTXt</c> chunk, uncompressed, or none when it is empty.</summary>
    public static byte[] Png(ReadOnlySpan<byte> png, ReadOnlySpan<byte> packet)
    {
        var chunks = PngChunks.Read(png);
        if (chunks.Count == 0 || chunks[0].Type != PngChunk.Ihdr)
            throw new ImageDecodeException("PNG does not start with IHDR.");
        var insertAt = 1;
        for (var i = 0; i < chunks.Count; i++)
        {
            if (IsXmp(png, chunks[i]))
            {
                insertAt = i;
                break;
            }
        }

        // keyword\0, not compressed, method 0, no language\0, no translated keyword\0, the packet.
        var data = new byte[PngKeyword.Length + 4 + packet.Length];
        PngKeyword.CopyTo(data);
        packet.CopyTo(data.AsSpan(PngKeyword.Length + 4));

        using var output = new MemoryStream(png.Length + data.Length + 12);
        output.Write(png[..PngChunks.SignatureLength]);
        for (var i = 0; i < chunks.Count; i++)
        {
            if (i == insertAt && !packet.IsEmpty)
                PngChunkWriter.Write(output, InternationalText, data);
            var chunk = chunks[i];
            if (!IsXmp(png, chunk))
                output.Write(png.Slice(chunk.DataOffset - 8, chunk.DataLength + 12));
        }

        return output.ToArray();
    }

    private static int First(ReadOnlySpan<byte> jpeg, List<JpegSegment> segments, ReadOnlySpan<byte> header)
    {
        for (var i = 0; i < segments.Count; i++)
        {
            if (IsApp1(jpeg, segments[i], header))
                return i;
        }

        return -1;
    }

    private static bool IsApp1(ReadOnlySpan<byte> jpeg, JpegSegment segment, ReadOnlySpan<byte> header) =>
        segment.Marker == JpegSegments.App1 && jpeg.Slice(segment.DataOffset, segment.DataLength).StartsWith(header);

    private static bool IsXmp(ReadOnlySpan<byte> png, PngChunk chunk) =>
        chunk.Type == InternationalText && png.Slice(chunk.DataOffset, chunk.DataLength).StartsWith(PngKeyword);

    // Each part: the header, the GUID, the whole packet's length and this part's offset, both big-endian, then the bytes.
    private static void WriteExtension(Stream output, byte[] extended)
    {
        var guid = Encoding.ASCII.GetBytes(Guid(extended));
        Span<byte> numbers = stackalloc byte[8];
        for (var offset = 0; offset < extended.Length; offset += ExtendedPartBytes)
        {
            var part = extended.AsSpan(offset, Math.Min(ExtendedPartBytes, extended.Length - offset));
            BinaryPrimitives.WriteUInt32BigEndian(numbers, (uint)extended.Length);
            BinaryPrimitives.WriteUInt32BigEndian(numbers[4..], (uint)offset);
            WriteSegment(output, [.. ExtendedHeader, .. guid, .. numbers], part);
        }
    }

    private static void WriteSegment(Stream output, ReadOnlySpan<byte> header, ReadOnlySpan<byte> data)
    {
        Span<byte> marker = stackalloc byte[4];
        marker[0] = 0xFF;
        marker[1] = JpegSegments.App1;
        BinaryPrimitives.WriteUInt16BigEndian(marker[2..], (ushort)(2 + header.Length + data.Length));
        output.Write(marker);
        output.Write(header);
        output.Write(data);
    }
}
