using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Keeps a JPEG's multi-picture (MPF) index pointing at its images when a metadata segment is rewritten. The index, an
///     APP2 segment starting "MPF\0", gives each image after the first as an offset from the index's own header; those images
///     follow the first one's end, so they move by however much the file grew or shrank, and the header by however much the
///     segments before it did. A segment that changes size after the index therefore shifts every offset by the difference.
/// </summary>
internal static class MultiPictureIndex
{
    private const ushort Entries = 0xB002;
    private const int EntrySize = 16;

    private static ReadOnlySpan<byte> Header => "MPF\0"u8;

    /// <summary>
    ///     Corrects, in <paramref name="rewritten" />, the image offsets of the index <paramref name="original" /> carried. A
    ///     file without an index, or with one that does not parse, is left as it is.
    /// </summary>
    public static void Follow(ReadOnlySpan<byte> original, byte[] rewritten)
    {
        if (TiffHeader(original) is not { } before || TiffHeader(rewritten) is not { } after)
            return;
        var shift = (long)(rewritten.Length - original.Length) - (after - before);
        if (shift == 0)
            return;

        var tiff = rewritten.AsSpan(after);
        var bigEndian = tiff.StartsWith("MM"u8);
        if ((!bigEndian && !tiff.StartsWith("II"u8)) || tiff.Length < 8)
            return;
        var ifd = Read32(tiff[4..], bigEndian);
        if (ifd > tiff.Length - 2)
            return;
        var count = Read16(tiff[(int)ifd..], bigEndian);
        for (var i = 0; i < count; i++)
        {
            var entry = (int)ifd + 2 + 12 * i;
            if (entry + 12 > tiff.Length)
                return;
            if (Read16(tiff[entry..], bigEndian) != Entries)
                continue;
            var length = Read32(tiff[(entry + 4)..], bigEndian);
            var at = Read32(tiff[(entry + 8)..], bigEndian);
            if (at > tiff.Length || length > tiff.Length - at)
                return;
            for (var image = (int)at; image + EntrySize <= at + length; image += EntrySize)
            {
                var offset = tiff.Slice(image + 8, 4);
                var value = Read32(offset, bigEndian);
                // The first image's offset is 0 by definition; it is where the file starts.
                if (value == 0 || value + shift is < 0 or > uint.MaxValue)
                    continue;
                Write32(offset, (uint)(value + shift), bigEndian);
            }
        }
    }

    // Where the index's TIFF header lies in the file, or null without an index.
    private static int? TiffHeader(ReadOnlySpan<byte> jpeg)
    {
        foreach (var segment in JpegSegments.Read(jpeg, out _, prefixOnly: true))
        {
            if (segment.Marker == 0xE2 && jpeg.Slice(segment.DataOffset, segment.DataLength).StartsWith(Header))
                return segment.DataOffset + Header.Length;
        }

        return null;
    }

    private static ushort Read16(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data) : BinaryPrimitives.ReadUInt16LittleEndian(data);

    private static uint Read32(ReadOnlySpan<byte> data, bool bigEndian) =>
        bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data) : BinaryPrimitives.ReadUInt32LittleEndian(data);

    private static void Write32(Span<byte> data, uint value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(data, value);
    }
}
