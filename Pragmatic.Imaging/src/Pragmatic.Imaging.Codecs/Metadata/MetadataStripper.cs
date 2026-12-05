namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Removes the metadata of a JPEG, PNG or WebP by copying the file without it: the pixels are never decoded, so a JPEG
///     or a lossy WebP keeps its exact compressed data and loses no quality. What stays is what <see cref="KeptMetadata" /> names, and what the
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

    /// <summary>
    ///     The WebP with only what <paramref name="keep" /> names of its metadata: the image chunks, the colour profile when
    ///     named, and the EXIF tags kept. A WebP holds no comments or IPTC.
    /// </summary>
    public static byte[] StripWebp(ReadOnlySpan<byte> webp, KeptMetadata keep = StripExifKeeps) =>
        WebpRewriter.Write(webp, KeptExif(webp, keep), xmp: [], keep);

    /// <summary>
    ///     The TIFF with only what <paramref name="keep" /> names of its metadata, the entries of its image always kept and its
    ///     pages after the first as they are. A TIFF holds no comments. Unlike the other containers, its metadata is its own
    ///     first directory: one too hostile to read is refused, since the image could not be found without it.
    /// </summary>
    /// <exception cref="MetadataException">The file's directories are over the limits, or loop.</exception>
    /// <exception cref="NotSupportedException">The file is a BigTIFF.</exception>
    public static byte[] StripTiff(ReadOnlySpan<byte> tiff, KeptMetadata keep = StripExifKeeps)
    {
        if (TiffRewriter.IsBigTiff(tiff))
            throw new NotSupportedException("Writing metadata is not supported for BigTIFF.");
        return TiffMetadataWriter.Strip(tiff, keep);
    }

    // The new EXIF block: the tags kept, or empty for none.
    private static byte[] KeptExif(ReadOnlySpan<byte> file, KeptMetadata keep)
    {
        if (!keep.HasFlag(KeptMetadata.Orientation) && !keep.HasFlag(KeptMetadata.Copyright))
            return [];

        var exif = ReadOrNull(file);
        var editor = new ExifEditor(exif?.BigEndian ?? true);
        // A JPEG's or PNG's orientation is read the lenient way the decoder reads it; a WebP's, which the decoder does not
        // apply, from the block.
        var webp = file.Length >= 12 && file.StartsWith("RIFF"u8);
        var orientation = webp ? (exif?.Orientation ?? 1) : ExifOrientation.Read(file);
        if (keep.HasFlag(KeptMetadata.Orientation) && orientation is not 1)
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
