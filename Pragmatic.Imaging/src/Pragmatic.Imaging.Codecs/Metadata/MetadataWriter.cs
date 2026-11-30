namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Changes the EXIF of a JPEG or a PNG without decoding it: the file is copied with its EXIF block replaced, so a JPEG's
///     entropy-coded data and every other segment or chunk come out byte for byte.
/// </summary>
public static class MetadataWriter
{
    /// <summary>
    ///     The file with <paramref name="tiff" /> as its EXIF block (the TIFF structure, as <see cref="ExifEditor.ToBlock" />
    ///     writes it), where the old one was; an empty block removes it.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is neither a JPEG nor a PNG.</exception>
    /// <exception cref="MetadataException">The block is larger than a JPEG segment holds.</exception>
    public static byte[] ReplaceExif(ReadOnlySpan<byte> file, ReadOnlySpan<byte> tiff)
    {
        if (IsJpeg(file))
            return MetadataRewriter.Jpeg(file, tiff, strip: null);
        if (IsPng(file))
            return MetadataRewriter.Png(file, tiff, strip: null);
        throw new NotSupportedException("Writing EXIF is supported for JPEG and PNG.");
    }

    /// <summary>
    ///     The file with its EXIF as <paramref name="edit" /> leaves it: the editor holds every tag the file carries, or none
    ///     when it carries no EXIF. An editor left without tags or thumbnail removes the block.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is neither a JPEG nor a PNG.</exception>
    /// <exception cref="MetadataException">The block read is over <paramref name="limits" /> or loops, or the one written is too large.</exception>
    public static byte[] EditExif(ReadOnlySpan<byte> file, Action<ExifEditor> edit, MetadataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (!IsJpeg(file) && !IsPng(file))
            throw new NotSupportedException("Writing EXIF is supported for JPEG and PNG.");
        var exif = ExifReader.FromImage(file, limits);
        var editor = exif is null ? new ExifEditor() : new ExifEditor(exif);
        edit(editor);
        var block = editor.Entries.Count == 0 && editor.Thumbnail.IsEmpty ? [] : editor.ToBlock();
        return ReplaceExif(file, block);
    }

    /// <summary>
    ///     The file without its EXIF GPS directory, every other tag kept. A file without one comes back unchanged.
    /// </summary>
    /// <remarks>A position written in XMP (<c>exif:GPSLatitude</c>) is not reached: XMP is not read yet.</remarks>
    /// <exception cref="NotSupportedException">The file is neither a JPEG nor a PNG.</exception>
    /// <exception cref="MetadataException">The block is over <paramref name="limits" /> or loops.</exception>
    public static byte[] RemoveGps(ReadOnlySpan<byte> file, MetadataLimits? limits = null)
    {
        if (!IsJpeg(file) && !IsPng(file))
            throw new NotSupportedException("Writing EXIF is supported for JPEG and PNG.");
        var exif = ExifReader.FromImage(file, limits);
        if (exif is null || !exif.Entries.Any(e => e.Ifd == ExifIfd.Gps))
            return file.ToArray();
        return EditExif(file, editor => editor.RemoveDirectory(ExifIfd.Gps), limits);
    }

    private static bool IsJpeg(ReadOnlySpan<byte> file) => file.Length >= 2 && file[0] == 0xFF && file[1] == 0xD8;

    private static bool IsPng(ReadOnlySpan<byte> file) => file.Length >= 8 && file[0] == 0x89 && file[1..].StartsWith("PNG"u8);
}
