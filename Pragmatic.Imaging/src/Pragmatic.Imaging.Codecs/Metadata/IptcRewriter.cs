using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Copies a JPEG or a PNG with its IPTC-IIM block replaced, never decoding the pixels: every other segment or chunk, and
///     every other Photoshop resource, comes out byte for byte.
/// </summary>
/// <remarks>
///     <para>
///         A JPEG's Photoshop resources are written again as APP13 segments where the first one was; without any, after the
///         last APP1 (EXIF, XMP), else after a leading JFIF segment. A multi-picture index after them is kept pointing at its
///         images (<see cref="MultiPictureIndex" />).
///     </para>
///     <para>
///         A PNG's profile is written as ExifTool writes it: a zTXt "Raw profile type iptc" holding the Photoshop resources
///         in hexadecimal, where the old one was, else after IHDR.
///     </para>
/// </remarks>
internal static class IptcRewriter
{
    // What one APP13 segment carries after its header: a segment's 65,535 bytes less the length field and the header.
    private const int SegmentResources = ushort.MaxValue - 2 - 14;

    private const byte App0 = 0xE0, App13 = 0xED;
    private const uint CompressedText = 0x7A545874;

    private static ReadOnlySpan<byte> PhotoshopHeader => "Photoshop 3.0\0"u8;

    /// <summary>The JPEG with <paramref name="block" /> as its IPTC, or none when it is empty.</summary>
    /// <exception cref="MetadataException">The Photoshop resources it has are damaged, or over <paramref name="limits" />.</exception>
    public static byte[] Jpeg(ReadOnlySpan<byte> jpeg, ReadOnlySpan<byte> block, MetadataLimits limits)
    {
        var resources = PhotoshopResources.WithIptc(EmbeddedIptc.JpegResources(jpeg, limits) ?? [], block);
        var segments = JpegSegments.Read(jpeg, out _);
        int first = -1, lastApp1 = -1;
        for (var i = 0; i < segments.Count; i++)
        {
            if (first < 0 && IsPhotoshop(jpeg, segments[i]))
                first = i;
            if (segments[i].Marker == JpegSegments.App1)
                lastApp1 = i;
        }

        var insertAt = first >= 0 ? first : lastApp1 >= 0 ? lastApp1 + 1 : segments.Count > 0 && segments[0].Marker == App0 ? 1 : 0;

        using var output = new MemoryStream(jpeg.Length + resources.Length + 64);
        output.Write(jpeg[..2]);
        var copied = 2;
        for (var i = 0; i <= segments.Count; i++)
        {
            if (i == insertAt)
                WriteSegments(output, resources);
            if (i == segments.Count)
                break;

            var segment = segments[i];
            var end = segment.Offset + segment.Length;
            if (!IsPhotoshop(jpeg, segment))
                output.Write(jpeg[copied..end]);
            copied = end;
        }

        output.Write(jpeg[copied..]);
        var rewritten = output.ToArray();
        MultiPictureIndex.Follow(jpeg, rewritten);
        AfcpTrailer.Follow(jpeg, rewritten);
        return rewritten;
    }

    /// <summary>The PNG with <paramref name="block" /> as its IPTC profile, or none when it is empty.</summary>
    /// <exception cref="MetadataException">The profile's Photoshop resources are damaged, or over <paramref name="limits" />.</exception>
    public static byte[] Png(ReadOnlySpan<byte> png, ReadOnlySpan<byte> block, MetadataLimits limits)
    {
        var chunks = PngChunks.Read(png);
        if (chunks.Count == 0 || chunks[0].Type != PngChunk.Ihdr)
            throw new ImageDecodeException("PNG does not start with IHDR.");
        var old = EmbeddedIptc.PngProfile(png, limits);
        // A profile holding the datasets alone has no other resource to keep.
        var resources = PhotoshopResources.WithIptc(old is not null && old.AsSpan().StartsWith("8BIM"u8) ? old : [], block);
        var insertAt = 1;
        for (var i = 0; i < chunks.Count; i++)
        {
            if (EmbeddedIptc.IsPngProfile(png, chunks[i]))
            {
                insertAt = i;
                break;
            }
        }

        using var output = new MemoryStream(png.Length + resources.Length * 2 + 64);
        output.Write(png[..PngChunks.SignatureLength]);
        for (var i = 0; i < chunks.Count; i++)
        {
            if (i == insertAt && resources.Length > 0)
                PngChunkWriter.Write(output, CompressedText, Profile(resources));
            var chunk = chunks[i];
            if (!EmbeddedIptc.IsPngProfile(png, chunk))
                output.Write(png.Slice(chunk.DataOffset - 8, chunk.DataLength + 12));
        }

        return output.ToArray();
    }

    private static bool IsPhotoshop(ReadOnlySpan<byte> jpeg, JpegSegment segment) =>
        segment.Marker == App13 && jpeg.Slice(segment.DataOffset, segment.DataLength).StartsWith(PhotoshopHeader);

    // The resources split across as many APP13 segments as they need, each with its header.
    private static void WriteSegments(Stream output, ReadOnlySpan<byte> resources)
    {
        Span<byte> marker = stackalloc byte[4];
        for (var at = 0; at < resources.Length; at += SegmentResources)
        {
            var part = resources.Slice(at, Math.Min(SegmentResources, resources.Length - at));
            marker[0] = 0xFF;
            marker[1] = App13;
            BinaryPrimitives.WriteUInt16BigEndian(marker[2..], (ushort)(2 + PhotoshopHeader.Length + part.Length));
            output.Write(marker);
            output.Write(PhotoshopHeader);
            output.Write(part);
        }
    }

    // zTXt: the keyword, compression method 0, and "\nIPTC profile\n<length, in 8>\n<hexadecimal, 72 digits a line>\n" deflated.
    private static byte[] Profile(ReadOnlySpan<byte> resources)
    {
        var text = new StringBuilder();
        text.Append("\nIPTC profile\n").Append(resources.Length.ToString(System.Globalization.CultureInfo.InvariantCulture).PadLeft(8)).Append('\n');
        var hex = Convert.ToHexStringLower(resources);
        for (var at = 0; at < hex.Length; at += 72)
            text.Append(hex.AsSpan(at, Math.Min(72, hex.Length - at))).Append('\n');

        using var output = new MemoryStream();
        output.Write("Raw profile type iptc\0\0"u8);
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(Encoding.ASCII.GetBytes(text.ToString()));
        return output.ToArray();
    }
}
