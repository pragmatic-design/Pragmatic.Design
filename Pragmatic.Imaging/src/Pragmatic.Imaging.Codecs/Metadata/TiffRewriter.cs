using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Changes the metadata of a TIFF without touching its image. In a TIFF the metadata is not a block beside the image but
///     entries of its first directory, among those that locate the image, and the Exif, GPS and interoperability directories
///     they point to; so the directories are what is written, never the pixels.
/// </summary>
/// <remarks>
///     <para>
///         A directory whose entries change is written again after the end of the file, its entries in ascending order, and
///         what points to it follows: the header to a new first directory, which keeps the old one's link to the next page.
///         An entry that does not change keeps its field as it was, its value where it lay; so do the entries that locate and
///         describe the image (<see cref="TiffImageTags" />), the maker note among the Exif ones, and the entries a reader
///         skips. The pages after the first, and every directory they or the first one's SubIFDs reach, are not touched.
///     </para>
///     <para>
///         The bytes the old copies held are zeroed: a directory's table written again or removed, and the value of every
///         entry replaced or removed, so a GPS directory removed does not survive as orphaned bytes. A range something still
///         points to, as a value shared with a kept entry or the image's data, is left as it is.
///     </para>
/// </remarks>
internal static class TiffRewriter
{
    private const ushort ExifPointer = 0x8769, GpsPointer = 0x8825, InteroperabilityPointer = 0xA005;
    private const ushort ShortType = 3, LongType = 4, IfdType = 13;

    /// <summary>Whether the bytes start with a BigTIFF header, whose 64-bit offsets this writer does not read.</summary>
    public static bool IsBigTiff(ReadOnlySpan<byte> file) =>
        file.Length >= 4 && (file.StartsWith("II+\0"u8) || file.StartsWith("MM\0+"u8));

    /// <summary>
    ///     The metadata of a TIFF's EXIF, as a rewrite takes it: every entry but those of the image, which stay as the file
    ///     has them, and those of IFD1, which in a TIFF is the second page and is kept as it is.
    /// </summary>
    public static List<ExifEntry> Metadata(ExifData exif) =>
        [.. exif.Entries.Where(e => e.Ifd != ExifIfd.Thumbnail && !(e.Ifd == ExifIfd.Image && TiffImageTags.Contains(e.Tag)))];

    /// <summary>
    ///     The TIFF with <paramref name="metadata" /> as its metadata: its first directory's entries other than the image's,
    ///     and its Exif, interoperability and GPS directories. A directory left without entries goes. An entry of the image,
    ///     or of IFD1, given here is ignored: the caller refuses an edit that changes one. A file the metadata does not change
    ///     comes back as it was.
    /// </summary>
    /// <exception cref="ImageDecodeException">The first directory does not lie inside the file.</exception>
    /// <exception cref="MetadataException">The file's directories are over <paramref name="limits" />, or loop.</exception>
    public static byte[] Write(ReadOnlySpan<byte> tiff, IEnumerable<ExifEntry> metadata, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        var bigEndian = tiff[0] == 'M';
        var source = ExifReader.FromImage(tiff, limits) ?? throw new ImageDecodeException("TIFF: the file has no first directory.");
        var first = TiffTable.Read(tiff, TiffTable.U32(tiff[4..], bigEndian), bigEndian)
                    ?? throw new ImageDecodeException("TIFF: the first directory lies outside the file.");
        var exifTable = Pointed(tiff, first, ExifPointer, bigEndian);
        TiffTable?[] olds = [first, exifTable, exifTable is null ? null : Pointed(tiff, exifTable, InteroperabilityPointer, bigEndian),
                             Pointed(tiff, first, GpsPointer, bigEndian)];
        var desired = metadata.Where(e => e.Ifd != ExifIfd.Thumbnail).ToLookup(e => e.Ifd);

        var interop = Build(tiff, olds[2], ExifIfd.Interoperability, desired, source, bigEndian, []);
        var exif = Build(tiff, olds[1], ExifIfd.Exif, desired, source, bigEndian, [(InteroperabilityPointer, interop)]);
        var gps = Build(tiff, olds[3], ExifIfd.Gps, desired, source, bigEndian, []);
        var image = Build(tiff, first, ExifIfd.Image, desired, source, bigEndian, [(ExifPointer, exif), (GpsPointer, gps)])!;

        TiffDirectoryPlan?[] all = [image, exif, interop, gps];
        var removed = olds.Where((old, i) => old is not null && all[i] is null).Select(old => old!).ToList();
        if (all.All(d => d is not { Rewrite: true }) && removed.Count == 0)
            return tiff.ToArray();

        var position = Even(tiff.Length);
        foreach (var directory in all)
        {
            if (directory is not { Rewrite: true })
                continue;
            directory.Location = position;
            position += 2 + 12L * directory.Fields.Count + 4;
            foreach (var field in directory.Fields.Where(f => f.Value is { Length: > 4 }))
            {
                field.ValueAt = position;
                position = Even(position + field.Value!.Length);
            }
        }

        var output = new byte[position];
        tiff.CopyTo(output);
        Zero(output, tiff.Length, Dead(all, removed), Merge(Live(all, first, tiff, bigEndian, limits)));
        foreach (var directory in all)
        {
            if (directory is { Rewrite: true })
                WriteTable(output, directory, directory == image ? first.Next : 0u, bigEndian);
        }

        Write32(output.AsSpan(4), (uint)image.Location, bigEndian);
        return output;
    }

    // The directory an entry of `table` points to, when the pointer is there and the table it names lies inside the file.
    private static TiffTable? Pointed(ReadOnlySpan<byte> tiff, TiffTable table, ushort pointer, bool bigEndian) =>
        table.Fields.Find(f => f.Tag == pointer) is { } field ? TiffTable.Read(tiff, TiffTable.U32(field.Field, bigEndian), bigEndian) : null;

    // The new directory: the fields kept as they were, the entries given, and the pointers to the directories under it.
    // Null when it has nothing to hold.
    private static TiffDirectoryPlan? Build(ReadOnlySpan<byte> tiff, TiffTable? old, ExifIfd ifd, ILookup<ExifIfd, ExifEntry> desired,
        ExifData source, bool bigEndian, (ushort Tag, TiffDirectoryPlan? Target)[] pointers)
    {
        var image = ifd == ExifIfd.Image;
        var given = desired[ifd].Where(e => !(image && TiffImageTags.Contains(e.Tag))).ToList();
        var children = pointers.Count(p => p.Target is not null);
        if (!image && given.Count == 0 && children == 0)
            return null;

        var known = source.Entries.Where(e => e.Ifd == ifd).Select(e => e.Tag).ToHashSet();
        var directory = new TiffDirectoryPlan(old);

        // An entry of the image, and one the reader skipped, which no edit can have meant, stay as they are.
        foreach (var field in old?.Fields ?? [])
        {
            if (pointers.Any(p => p.Tag == field.Tag))
                continue;
            if (image && TiffImageTags.Contains(field.Tag) || !known.Contains(field.Tag))
                Keep(directory, field);
        }

        foreach (var entry in given)
        {
            TiffField? match = null;
            foreach (var field in old?.Fields ?? [])
            {
                if (!directory.Kept.Contains(field) && field.Tag == entry.Tag && field.Type == (ushort)entry.Type && field.Count == entry.Count
                    && Value(tiff, field) is { } value && value.AsSpan().SequenceEqual(entry.Value))
                {
                    match = field;
                    break;
                }
            }

            if (match is not null)
                Keep(directory, match);
            else
                directory.Fields.Add(TiffFieldPlan.New(entry.Tag, (ushort)entry.Type, entry.Count, entry.Value.ToArray()));
        }

        foreach (var (tag, target) in pointers)
        {
            if (target is null)
                continue;
            var oldPointer = old?.Fields.Find(f => f.Tag == tag);
            if (oldPointer is not null && target is { Rewrite: false, Old: { } targetOld } && TiffTable.U32(oldPointer.Field, bigEndian) == targetOld.Offset)
                Keep(directory, oldPointer);
            else
                directory.Fields.Add(TiffFieldPlan.Pointer(tag, target));
        }

        directory.Fields.Sort((a, b) => a.Tag.CompareTo(b.Tag));
        directory.Rewrite = old is null || directory.Kept.Count != old.Fields.Count || directory.Fields.Any(f => f.Source is null);
        directory.Location = old?.Offset ?? 0;
        return directory;
    }

    private static void Keep(TiffDirectoryPlan directory, TiffField field)
    {
        directory.Fields.Add(TiffFieldPlan.Kept(field));
        directory.Kept.Add(field);
    }

    // What the old copies held: each table written again or removed, and the value of each entry not kept.
    private static List<(long Start, long End)> Dead(TiffDirectoryPlan?[] all, List<TiffTable> removed)
    {
        var dead = new List<(long, long)>();
        foreach (var directory in all)
        {
            if (directory is not { Rewrite: true, Old: { } old })
                continue;
            dead.Add((old.Offset, old.Offset + old.Length));
            dead.AddRange(old.Fields.Where(f => !directory.Kept.Contains(f)).Select(Range));
        }

        foreach (var table in removed)
        {
            dead.Add((table.Offset, table.Offset + table.Length));
            dead.AddRange(table.Fields.Select(Range));
        }

        return dead;
    }

    // What something kept still points to: the values of the fields kept, the tables not written again, the image's data,
    // and everything the pages after the first and the SubIFDs reach.
    private static List<(long Start, long End)> Live(TiffDirectoryPlan?[] all, TiffTable first, ReadOnlySpan<byte> tiff, bool bigEndian, MetadataLimits limits)
    {
        var live = new List<(long, long)>();
        foreach (var directory in all)
        {
            if (directory is null)
                continue;
            if (directory is { Rewrite: false, Old: { } unchanged })
                live.Add((unchanged.Offset, unchanged.Offset + unchanged.Length));
            live.AddRange(directory.Kept.Select(Range));
        }

        var visited = new HashSet<long> { first.Offset };
        Data(tiff, first, bigEndian, live);
        foreach (var offset in Numbers(tiff, first.Fields.Find(f => f.Tag == TiffImageTags.SubIfds), bigEndian))
            Walk(tiff, offset, bigEndian, live, visited, limits);
        Walk(tiff, first.Next, bigEndian, live, visited, limits);
        return live;
    }

    // A chain of directories, and every directory their pointers name, with their values and image data.
    private static void Walk(ReadOnlySpan<byte> tiff, long offset, bool bigEndian, List<(long, long)> live, HashSet<long> visited, MetadataLimits limits)
    {
        while (offset != 0 && visited.Add(offset))
        {
            if (visited.Count > limits.MaximumDirectories)
                throw new MetadataException($"The TIFF holds more than {limits.MaximumDirectories} directories.", MetadataError.TooManyEntries);
            if (TiffTable.Read(tiff, offset, bigEndian) is not { } table)
                return;
            live.Add((table.Offset, table.Offset + table.Length));
            live.AddRange(table.Fields.Select(Range));
            Data(tiff, table, bigEndian, live);
            foreach (var field in table.Fields.Where(f => f.Tag is TiffImageTags.SubIfds or ExifPointer or GpsPointer or InteroperabilityPointer))
            {
                foreach (var pointed in Numbers(tiff, field, bigEndian))
                    Walk(tiff, pointed, bigEndian, live, visited, limits);
            }

            offset = table.Next;
        }
    }

    // The image data a directory locates: its strips or tiles, and an old-style JPEG stream.
    private static void Data(ReadOnlySpan<byte> tiff, TiffTable table, bool bigEndian, List<(long, long)> live)
    {
        ReadOnlySpan<(ushort Offsets, ushort Lengths)> pairs =
        [
            (TiffImageTags.StripOffsets, TiffImageTags.StripByteCounts), (TiffImageTags.TileOffsets, TiffImageTags.TileByteCounts),
            (TiffImageTags.JpegInterchangeFormat, TiffImageTags.JpegInterchangeFormatLength),
        ];
        foreach (var (offsets, lengths) in pairs)
        {
            var starts = Numbers(tiff, table.Fields.Find(f => f.Tag == offsets), bigEndian);
            var sizes = Numbers(tiff, table.Fields.Find(f => f.Tag == lengths), bigEndian);
            for (var i = 0; i < Math.Min(starts.Count, sizes.Count); i++)
                live.Add((starts[i], starts[i] + sizes[i]));
        }
    }

    // A Short, Long or IFD field's numbers; none for another type, or a value outside the file.
    private static List<long> Numbers(ReadOnlySpan<byte> tiff, TiffField? field, bool bigEndian)
    {
        if (field is null || field.Type is not (ShortType or LongType or IfdType))
            return [];
        var size = field.Type == ShortType ? 2 : 4;
        var length = (long)size * field.Count;
        ReadOnlySpan<byte> value;
        if (length <= 4)
            value = field.Field.AsSpan(0, (int)length);
        else if (TiffTable.U32(field.Field, bigEndian) + length <= tiff.Length)
            value = tiff.Slice((int)TiffTable.U32(field.Field, bigEndian), (int)length);
        else
            return [];

        var numbers = new List<long>((int)field.Count);
        for (var at = 0; at + size <= value.Length; at += size)
            numbers.Add(size == 2 ? TiffTable.U16(value[at..], bigEndian) : TiffTable.U32(value[at..], bigEndian));
        return numbers;
    }

    // The value's bytes, in the field or where it points; null when they do not lie inside the file.
    private static byte[]? Value(ReadOnlySpan<byte> tiff, TiffField field)
    {
        if (!field.Known)
            return null;
        if (field.ValueOffset < 0)
            return field.Field.AsSpan(0, (int)field.ValueLength).ToArray();
        return field.ValueOffset + field.ValueLength <= tiff.Length ? tiff.Slice((int)field.ValueOffset, (int)field.ValueLength).ToArray() : null;
    }

    private static (long Start, long End) Range(TiffField field) =>
        field is { ValueOffset: >= 0, Known: true } ? (field.ValueOffset, field.ValueOffset + field.ValueLength) : (0, 0);

    // The ranges, sorted and with every overlap joined, so that one search finds whether an offset is covered.
    private static List<(long Start, long End)> Merge(List<(long Start, long End)> ranges)
    {
        var merged = new List<(long Start, long End)>();
        foreach (var (start, end) in ranges.Where(r => r.End > r.Start).OrderBy(r => r.Start))
        {
            if (merged.Count > 0 && start <= merged[^1].End)
                merged[^1] = (merged[^1].Start, Math.Max(merged[^1].End, end));
            else
                merged.Add((start, end));
        }

        return merged;
    }

    // Zeroes every dead byte of the old file that no live range covers; the header is never dead.
    private static void Zero(byte[] output, int length, List<(long Start, long End)> dead, List<(long Start, long End)> live)
    {
        foreach (var (start, end) in dead)
        {
            for (var at = Math.Max(start, 8); at < Math.Min(end, length); at++)
            {
                if (!Covered(live, at))
                    output[at] = 0;
            }
        }
    }

    private static bool Covered(List<(long Start, long End)> merged, long at)
    {
        int low = 0, high = merged.Count - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            if (merged[middle].End <= at)
                low = middle + 1;
            else if (merged[middle].Start > at)
                high = middle - 1;
            else
                return true;
        }

        return false;
    }

    private static void WriteTable(byte[] output, TiffDirectoryPlan directory, uint next, bool bigEndian)
    {
        var at = (int)directory.Location;
        Write16(output.AsSpan(at), (ushort)directory.Fields.Count, bigEndian);
        at += 2;
        foreach (var field in directory.Fields)
        {
            Write16(output.AsSpan(at), field.Tag, bigEndian);
            Write16(output.AsSpan(at + 2), field.Type, bigEndian);
            Write32(output.AsSpan(at + 4), field.Count, bigEndian);
            if (field.Source is { } kept)
            {
                kept.Field.CopyTo(output.AsSpan(at + 8));
            }
            else if (field.Points is { } target)
            {
                Write32(output.AsSpan(at + 8), (uint)target.Location, bigEndian);
            }
            else if (field.Value!.Length <= 4)
            {
                field.Value.CopyTo(output.AsSpan(at + 8));
            }
            else
            {
                Write32(output.AsSpan(at + 8), (uint)field.ValueAt, bigEndian);
                field.Value.CopyTo(output.AsSpan((int)field.ValueAt));
            }

            at += 12;
        }

        Write32(output.AsSpan(at), next, bigEndian);
    }

    private static long Even(long offset) => (offset + 1) & ~1L;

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
}
