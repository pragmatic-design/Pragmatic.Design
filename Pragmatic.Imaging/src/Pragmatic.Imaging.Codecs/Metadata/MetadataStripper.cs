namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Removes the metadata of a JPEG or a PNG by copying the file without it: the pixels are never decoded, so a JPEG keeps
///     its exact compressed data and loses no quality. What stays is what <see cref="KeptMetadata" /> names, and what the
///     image needs to decode and show right.
/// </summary>
/// <remarks>
///     The EXIF tags kept (orientation, copyright) are written alone in a new EXIF block, in the source's byte order: no
///     camera, no GPS, no timestamps. Applying the orientation to the pixels instead would mean re-encoding the JPEG, the loss
///     this exists to avoid; dropping it would show a phone photo on its side. A block refused as hostile keeps only its
///     orientation, read the lenient way the decoder reads it.
/// </remarks>
public static class MetadataStripper
{
    /// <summary>What <c>ImageConverter.StripExif</c> keeps: the orientation, the colour profile, comments and IPTC.</summary>
    public const KeptMetadata StripExifKeeps = KeptMetadata.Orientation | KeptMetadata.ColourProfile | KeptMetadata.Comments | KeptMetadata.Iptc;

    /// <summary>The JPEG with only what <paramref name="keep" /> names of its metadata.</summary>
    public static byte[] StripJpeg(ReadOnlySpan<byte> jpeg, KeptMetadata keep = StripExifKeeps) =>
        MetadataRewriter.Jpeg(jpeg, KeptExif(jpeg, keep), keep);

    /// <summary>The PNG with only what <paramref name="keep" /> names of its metadata.</summary>
    public static byte[] StripPng(ReadOnlySpan<byte> png, KeptMetadata keep = StripExifKeeps) =>
        MetadataRewriter.Png(png, KeptExif(png, keep), keep);

    // The new EXIF block: the tags kept, or empty for none.
    private static byte[] KeptExif(ReadOnlySpan<byte> file, KeptMetadata keep)
    {
        if (!keep.HasFlag(KeptMetadata.Orientation) && !keep.HasFlag(KeptMetadata.Copyright))
            return [];

        var exif = ReadOrNull(file);
        var editor = new ExifEditor(exif?.BigEndian ?? true);
        if (keep.HasFlag(KeptMetadata.Orientation) && ExifOrientation.Read(file) is var orientation and not 1)
            editor.SetShort(ExifIfd.Image, ExifTags.Orientation, (ushort)orientation);
        if (keep.HasFlag(KeptMetadata.Copyright) && exif is not null)
        {
            foreach (var tag in (ReadOnlySpan<ushort>)[ExifTags.Artist, ExifTags.Copyright])
            {
                if (exif.Find(ExifIfd.Image, tag) is { } entry)
                    editor.SetRaw(ExifIfd.Image, tag, entry.Type, entry.Value);
            }
        }

        return editor.Entries.Count == 0 ? [] : editor.ToBlock();
    }

    // A strip removes; a block too hostile to read is removed whole, not a reason to refuse the strip.
    private static ExifData? ReadOrNull(ReadOnlySpan<byte> file)
    {
        try
        {
            return ExifReader.FromImage(file);
        }
        catch (MetadataException)
        {
            return null;
        }
    }
}
