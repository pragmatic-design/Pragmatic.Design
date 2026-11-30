using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Writes an EXIF block as a TIFF structure: IFD0, then the Exif, interoperability and GPS directories its pointers name,
///     then IFD1 and its thumbnail. Each directory lists its tags in ascending order, as TIFF requires, and is followed by
///     the values that do not fit in an entry, each on an even offset.
/// </summary>
/// <remarks>
///     A maker note read from a block goes back at the offset it was read from, before every directory, with zeros between
///     the header and it: its inside addresses the block's start in many makers' formats, which a reader cannot rewrite
///     without knowing each of them.
/// </remarks>
internal static class ExifWriter
{
    private const ushort ExifPointer = 0x8769, GpsPointer = 0x8825, InteroperabilityPointer = 0xA005;
    private const ushort ThumbnailOffset = 0x0201, ThumbnailLength = 0x0202;
    private const int HeaderLength = 8;

    private static readonly ExifIfd[] Order = [ExifIfd.Image, ExifIfd.Exif, ExifIfd.Interoperability, ExifIfd.Gps, ExifIfd.Thumbnail];

    public static byte[] Write(IReadOnlyList<ExifEntry> entries, byte[]? thumbnail, bool bigEndian)
    {
        var directories = new Dictionary<ExifIfd, List<Item>>();
        foreach (var ifd in Order)
            directories[ifd] = [];

        ExifEntry? makerNote = null;
        foreach (var entry in entries)
        {
            if (entry.Ifd == ExifIfd.Exif && entry.Tag == ExifTags.MakerNote && entry.ValueOffset >= HeaderLength && entry.Value.Length > 4)
                makerNote = entry;
            directories[entry.Ifd].Add(new Item(entry.Tag, entry.Type, entry.Count, entry.Value.ToArray(), null));
        }

        var hasInteroperability = directories[ExifIfd.Interoperability].Count > 0;
        var hasExif = hasInteroperability || directories[ExifIfd.Exif].Count > 0;
        var hasGps = directories[ExifIfd.Gps].Count > 0;
        var hasThumbnailIfd = thumbnail is not null || directories[ExifIfd.Thumbnail].Count > 0;

        if (hasExif)
            directories[ExifIfd.Image].Add(Pointer(ExifPointer, ExifIfd.Exif));
        if (hasGps)
            directories[ExifIfd.Image].Add(Pointer(GpsPointer, ExifIfd.Gps));
        if (hasInteroperability)
            directories[ExifIfd.Exif].Add(Pointer(InteroperabilityPointer, ExifIfd.Interoperability));
        if (thumbnail is not null)
        {
            directories[ExifIfd.Thumbnail].Add(new Item(ThumbnailOffset, ExifType.Long, 1, new byte[4], null));
            var length = new byte[4];
            Write32(length, (uint)thumbnail.Length, bigEndian);
            directories[ExifIfd.Thumbnail].Add(new Item(ThumbnailLength, ExifType.Long, 1, length, null));
        }

        var written = new List<ExifIfd>();
        foreach (var ifd in Order)
        {
            var include = ifd switch
            {
                ExifIfd.Image => true,
                ExifIfd.Exif => hasExif,
                ExifIfd.Interoperability => hasInteroperability,
                ExifIfd.Gps => hasGps,
                _ => hasThumbnailIfd,
            };
            if (!include)
                continue;
            directories[ifd] = [.. directories[ifd].OrderBy(item => item.Tag)];
            written.Add(ifd);
        }

        // Layout: where each directory, each long value and the thumbnail go.
        var position = HeaderLength;
        if (makerNote is not null)
            position = Even(makerNote.ValueOffset + makerNote.Value.Length);
        var offsets = new Dictionary<ExifIfd, int>();
        var valueOffsets = new Dictionary<Item, int>(ReferenceEqualityComparer.Instance);
        foreach (var ifd in written)
        {
            offsets[ifd] = position;
            var items = directories[ifd];
            position += 2 + 12 * items.Count + 4;
            foreach (var item in items)
            {
                if (item.Value.Length <= 4)
                    continue;
                if (makerNote is not null && ifd == ExifIfd.Exif && item.Tag == ExifTags.MakerNote)
                {
                    valueOffsets[item] = makerNote.ValueOffset;
                    continue;
                }

                valueOffsets[item] = position;
                position = Even(position + item.Value.Length);
            }
        }

        var thumbnailAt = position;
        position += thumbnail?.Length ?? 0;

        var block = new byte[position];
        block[0] = block[1] = (byte)(bigEndian ? 'M' : 'I');
        Write16(block.AsSpan(2), 42, bigEndian);
        Write32(block.AsSpan(4), (uint)offsets[ExifIfd.Image], bigEndian);
        if (makerNote is not null)
            makerNote.Value.CopyTo(block.AsSpan(makerNote.ValueOffset));

        foreach (var ifd in written)
        {
            var items = directories[ifd];
            var at = offsets[ifd];
            Write16(block.AsSpan(at), (ushort)items.Count, bigEndian);
            at += 2;
            foreach (var item in items)
            {
                Write16(block.AsSpan(at), item.Tag, bigEndian);
                Write16(block.AsSpan(at + 2), (ushort)item.Type, bigEndian);
                Write32(block.AsSpan(at + 4), item.Count, bigEndian);
                if (item.Points is { } target)
                    Write32(block.AsSpan(at + 8), (uint)offsets[target], bigEndian);
                else if (ifd == ExifIfd.Thumbnail && item.Tag == ThumbnailOffset && thumbnail is not null)
                    Write32(block.AsSpan(at + 8), (uint)thumbnailAt, bigEndian);
                else if (item.Value.Length <= 4)
                    item.Value.CopyTo(block.AsSpan(at + 8));
                else
                {
                    var valueAt = valueOffsets[item];
                    Write32(block.AsSpan(at + 8), (uint)valueAt, bigEndian);
                    if (!(makerNote is not null && ifd == ExifIfd.Exif && item.Tag == ExifTags.MakerNote))
                        item.Value.CopyTo(block.AsSpan(valueAt));
                }

                at += 12;
            }

            var next = ifd == ExifIfd.Image && hasThumbnailIfd ? (uint)offsets[ExifIfd.Thumbnail] : 0u;
            Write32(block.AsSpan(at), next, bigEndian);
        }

        thumbnail?.CopyTo(block.AsSpan(thumbnailAt));
        return block;
    }

    private static Item Pointer(ushort tag, ExifIfd target) => new(tag, ExifType.Long, 1, new byte[4], target);

    private static int Even(int offset) => (offset + 1) & ~1;

    private static void Write16(Span<byte> at, ushort value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt16BigEndian(at, value);
        else
            BinaryPrimitives.WriteUInt16LittleEndian(at, value);
    }

    private static void Write32(Span<byte> at, uint value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(at, value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(at, value);
    }

    private sealed record Item(ushort Tag, ExifType Type, uint Count, byte[] Value, ExifIfd? Points);
}
