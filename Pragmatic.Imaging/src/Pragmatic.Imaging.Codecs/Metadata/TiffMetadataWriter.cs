namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     The metadata edits of a TIFF, each a set of entries <see cref="TiffRewriter" /> writes as the file's metadata. The
///     EXIF is the first directory's own entries and the Exif, GPS and interoperability directories; XMP is tag 700, written
///     as bytes; IPTC is tag 33723, written as Longs as Photoshop and ExifTool write it, and the copy Photoshop's resources
///     (tag 34377) may hold is kept in step, its digest with it.
/// </summary>
internal static class TiffMetadataWriter
{
    private const ushort Orientation = 0x0112, Artist = 0x013B, Copyright = 0x8298;
    private const ushort Xmp = 0x02BC, Iptc = 0x83BB, Photoshop = 0x8649, IccProfile = 0x8773;

    /// <summary>The TIFF with its EXIF as <paramref name="edit" /> leaves it.</summary>
    /// <exception cref="ArgumentException">The edit changes an entry of the image, or of IFD1, which in a TIFF is the second page.</exception>
    public static byte[] EditExif(ReadOnlySpan<byte> tiff, Action<ExifEditor> edit, MetadataLimits? limits)
    {
        var exif = Read(tiff, limits);
        var editor = new ExifEditor(exif);
        edit(editor);
        RequireImageKept(new ExifEditor(exif), editor);
        return TiffRewriter.Write(tiff, editor.Entries, limits);
    }

    /// <summary>
    ///     The TIFF with the entries of <paramref name="block" /> as its EXIF; an empty block removes it. Its XMP, IPTC,
    ///     Photoshop resources and colour profile, entries of the same directory that other edits own, stay unless the block
    ///     names them.
    /// </summary>
    /// <exception cref="ArgumentException">The block gives an entry of the image another value, or holds an IFD1.</exception>
    public static byte[] ReplaceExif(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> block, MetadataLimits? limits)
    {
        var exif = Read(tiff, limits);
        var given = block.IsEmpty ? null : ExifReader.Read(block, limits);
        if (given is not null && (given.HasThumbnail || given.Entries.Any(e => e.Ifd == ExifIfd.Thumbnail)))
            throw new ArgumentException("A TIFF holds no EXIF thumbnail: its IFD1 is its second page.", nameof(block));
        foreach (var entry in given?.Entries.Where(e => e.Ifd == ExifIfd.Image && TiffImageTags.Contains(e.Tag)) ?? [])
        {
            if (exif.Find(ExifIfd.Image, entry.Tag) is not { } own || Key(own) != Key(entry))
                throw new ArgumentException($"Tag 0x{entry.Tag:X4} describes the TIFF's image; writing EXIF cannot change it.", nameof(block));
        }

        var entries = TiffRewriter.Metadata(exif).Where(e => e.Ifd == ExifIfd.Image && e.Tag is Xmp or Iptc or Photoshop or IccProfile
                                                             && given?.Find(ExifIfd.Image, e.Tag) is null).ToList();
        entries.AddRange(given is null ? [] : TiffRewriter.Metadata(given));
        return TiffRewriter.Write(tiff, entries, limits);
    }

    /// <summary>The TIFF with <paramref name="packet" /> as its XMP, or none when it is empty.</summary>
    public static byte[] ReplaceXmp(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> packet, MetadataLimits? limits)
    {
        var exif = Read(tiff, limits);
        var entries = TiffRewriter.Metadata(exif);
        entries.RemoveAll(e => e.Ifd == ExifIfd.Image && e.Tag == Xmp);
        if (!packet.IsEmpty)
            entries.Add(new ExifEntry(ExifIfd.Image, Xmp, ExifType.Byte, (uint)packet.Length, packet.ToArray(), exif.BigEndian));
        return TiffRewriter.Write(tiff, entries, limits);
    }

    /// <summary>
    ///     The TIFF with <paramref name="block" /> as its IPTC, or none when it is empty: tag 33723, padded with zeros to whole
    ///     Longs, and the block in Photoshop's resources when they hold one, their digest brought up to date.
    /// </summary>
    /// <exception cref="MetadataException">The Photoshop resources do not parse to their end.</exception>
    public static byte[] ReplaceIptc(ReadOnlySpan<byte> tiff, ReadOnlySpan<byte> block, MetadataLimits? limits)
    {
        var exif = Read(tiff, limits);
        var entries = TiffRewriter.Metadata(exif);
        entries.RemoveAll(e => e.Ifd == ExifIfd.Image && e.Tag == Iptc);
        if (!block.IsEmpty)
        {
            var padded = new byte[(block.Length + 3) / 4 * 4];
            block.CopyTo(padded);
            entries.Add(new ExifEntry(ExifIfd.Image, Iptc, ExifType.Long, (uint)(padded.Length / 4), padded, exif.BigEndian));
        }

        var photoshop = entries.FindIndex(e => e.Ifd == ExifIfd.Image && e.Tag == Photoshop);
        if (photoshop >= 0)
        {
            var resources = PhotoshopResources.WithIptc(entries[photoshop].Value, block, addWhenMissing: false);
            if (resources.Length == 0)
                entries.RemoveAt(photoshop);
            else
                entries[photoshop] = new ExifEntry(ExifIfd.Image, Photoshop, ExifType.Byte, (uint)resources.Length, resources, exif.BigEndian);
        }

        return TiffRewriter.Write(tiff, entries, limits);
    }

    /// <summary>
    ///     The TIFF with only what <paramref name="keep" /> names of its metadata: the orientation, the artist and the
    ///     copyright, the colour profile, the IPTC with Photoshop's resources. The entries of the image always stay; a TIFF has
    ///     no comment to keep.
    /// </summary>
    public static byte[] Strip(ReadOnlySpan<byte> tiff, KeptMetadata keep)
    {
        var exif = Read(tiff, null);
        var kept = exif.Entries.Where(e => e.Ifd == ExifIfd.Image && e.Tag switch
        {
            Orientation => keep.HasFlag(KeptMetadata.Orientation),
            Artist or Copyright => keep.HasFlag(KeptMetadata.Copyright),
            IccProfile => keep.HasFlag(KeptMetadata.ColourProfile),
            Iptc or Photoshop => keep.HasFlag(KeptMetadata.Iptc),
            _ => false,
        });
        return TiffRewriter.Write(tiff, kept);
    }

    private static ExifData Read(ReadOnlySpan<byte> tiff, MetadataLimits? limits) =>
        ExifReader.FromImage(tiff, limits) ?? throw new ImageDecodeException("TIFF: the file has no first directory.");

    // An edit sees every entry of the first directory, and IFD1 as the second page: changing any of what locates or
    // describes an image there would break it, so it is refused rather than ignored.
    private static void RequireImageKept(ExifEditor before, ExifEditor after)
    {
        var expected = Image(before);
        var actual = Image(after);
        var changed = expected.Except(actual).Concat(actual.Except(expected)).FirstOrDefault();
        if (changed is not null)
            throw new ArgumentException($"A metadata edit cannot change the TIFF's image: {changed} differs.", nameof(after));
        if (!before.Thumbnail.SequenceEqual(after.Thumbnail))
            throw new ArgumentException("A TIFF holds no EXIF thumbnail: its IFD1 is its second page.", nameof(after));
    }

    private static List<string> Image(ExifEditor editor) =>
    [
        .. editor.Entries.Where(e => e.Ifd == ExifIfd.Thumbnail || e.Ifd == ExifIfd.Image && TiffImageTags.Contains(e.Tag))
            .Select(Key).Order(StringComparer.Ordinal),
    ];

    private static string Key(ExifEntry entry) =>
        $"{entry.Ifd} tag 0x{entry.Tag:X4} ({entry.Type}[{entry.Count}] {Convert.ToHexString(entry.Value)})";
}
