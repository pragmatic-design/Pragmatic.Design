namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Changes the EXIF or the XMP of a JPEG, PNG, WebP or TIFF, and the IPTC of a JPEG, PNG or TIFF, without decoding it:
///     the file is copied with the block replaced, so a JPEG's entropy-coded data and every other segment or chunk come out
///     byte for byte. A TIFF's metadata is entries of its own directories, which are written again, never its image
///     (<see cref="TiffRewriter" />).
/// </summary>
public static class MetadataWriter
{
    /// <summary>
    ///     The file with <paramref name="tiff" /> as its EXIF block (the TIFF structure, as <see cref="ExifEditor.ToBlock" />
    ///     writes it), where the old one was; an empty block removes it. A TIFF takes the block's entries as its own, and
    ///     keeps its image's, its XMP, IPTC and colour profile unless the block names them.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG, WebP or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">The block is larger than a JPEG segment holds.</exception>
    /// <exception cref="ArgumentException">For a TIFF, the block changes an entry of the image, or holds an IFD1.</exception>
    public static byte[] ReplaceExif(ReadOnlySpan<byte> file, ReadOnlySpan<byte> tiff) => Writable(file, "Writing EXIF") switch
    {
        Container.Jpeg => MetadataRewriter.Jpeg(file, tiff, strip: null),
        Container.Png => MetadataRewriter.Png(file, tiff, strip: null),
        Container.Tiff => TiffMetadataWriter.ReplaceExif(file, tiff, limits: null),
        _ => WebpRewriter.Write(file, exif: tiff.ToArray(), xmp: null),
    };

    /// <summary>
    ///     The file with its EXIF as <paramref name="edit" /> leaves it: the editor holds every tag the file carries, or none
    ///     when it carries no EXIF. An editor left without tags or thumbnail removes the block. A TIFF's editor holds its
    ///     first directory and, as IFD1, its second page: an edit may change neither the entries of the image nor IFD1.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG, WebP or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">The block read is over <paramref name="limits" /> or loops, or the one written is too large.</exception>
    /// <exception cref="ArgumentException">For a TIFF, the edit changes an entry of the image, or IFD1.</exception>
    public static byte[] EditExif(ReadOnlySpan<byte> file, Action<ExifEditor> edit, MetadataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (Writable(file, "Writing EXIF") == Container.Tiff)
            return TiffMetadataWriter.EditExif(file, edit, limits);
        var exif = ExifReader.FromImage(file, limits);
        var editor = exif is null ? new ExifEditor() : new ExifEditor(exif);
        edit(editor);
        var block = editor.Entries.Count == 0 && editor.Thumbnail.IsEmpty ? [] : editor.ToBlock();
        return ReplaceExif(file, block);
    }

    /// <summary>
    ///     The file without a position: its EXIF GPS directory, and every XMP property or field named <c>GPS…</c>
    ///     (<see cref="XmpEditor.RemoveGps" />), a JPEG's extended packet included. Everything else is kept, and a file with
    ///     no position comes back unchanged.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG, WebP or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">
    ///     The EXIF block is over <paramref name="limits" /> or loops; the XMP packet or its extension is hostile, or not
    ///     XML, so whether it holds a position cannot be told (a strip removes it whole).
    /// </exception>
    public static byte[] RemoveGps(ReadOnlySpan<byte> file, MetadataLimits? limits = null)
    {
        Writable(file, "Writing metadata");
        var exif = ExifReader.FromImage(file, limits);
        var result = exif is not null && exif.Entries.Any(e => e.Ifd == ExifIfd.Gps)
            ? EditExif(file, editor => editor.RemoveDirectory(ExifIfd.Gps), limits)
            : file.ToArray();

        if (XmpOf(result, limits, extensionMatters: true) is not { } xmp)
            return result;
        var editor = new XmpEditor(xmp);
        return editor.RemoveGps() == 0 ? result : WriteXmp(result, editor);
    }

    /// <summary>
    ///     The file with <paramref name="packet" /> as its XMP, where the old packet was; an empty packet removes it. A JPEG's
    ///     extended packet goes with the one replaced.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG, WebP or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">The packet is larger than a JPEG segment holds.</exception>
    public static byte[] ReplaceXmp(ReadOnlySpan<byte> file, ReadOnlySpan<byte> packet) => Writable(file, "Writing XMP") switch
    {
        Container.Jpeg => XmpRewriter.Jpeg(file, packet, extended: []),
        Container.Png => XmpRewriter.Png(file, packet),
        Container.Tiff => TiffMetadataWriter.ReplaceXmp(file, packet, limits: null),
        _ => WebpRewriter.Write(file, exif: null, xmp: packet.ToArray()),
    };

    /// <summary>
    ///     The file with its XMP as <paramref name="edit" /> leaves it: the editor holds the packet the file carries, or a
    ///     new one when it carries none. A JPEG's extended packet is kept.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG, WebP or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">
    ///     The packet read is over <paramref name="limits" />, hostile, or not XML, which an edit would lose; or the one
    ///     written is too large for a JPEG segment.
    /// </exception>
    public static byte[] EditXmp(ReadOnlySpan<byte> file, Action<XmpEditor> edit, MetadataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(edit);
        Writable(file, "Writing XMP");
        var xmp = XmpOf(file, limits);
        var editor = xmp is null ? new XmpEditor() : new XmpEditor(xmp);
        edit(editor);
        return WriteXmp(file, editor);
    }

    /// <summary>
    ///     The file with <paramref name="block" /> as its IPTC-IIM (the datasets, as <see cref="IptcEditor.ToBlock" /> writes
    ///     them); an empty block removes it. A JPEG's other Photoshop resources are kept; a TIFF's hold the new block only
    ///     where they held the old one.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">The Photoshop resources around the block are damaged, or over <paramref name="limits" />.</exception>
    public static byte[] ReplaceIptc(ReadOnlySpan<byte> file, ReadOnlySpan<byte> block, MetadataLimits? limits = null)
    {
        limits ??= MetadataLimits.Default;
        return RequireIptcContainer(file, "Writing IPTC") switch
        {
            Container.Jpeg => IptcRewriter.Jpeg(file, block, limits),
            Container.Png => IptcRewriter.Png(file, block, limits),
            _ => TiffMetadataWriter.ReplaceIptc(file, block, limits),
        };
    }

    /// <summary>
    ///     The file with its IPTC-IIM as <paramref name="edit" /> leaves it: the editor holds every dataset the file carries,
    ///     or none when it carries no block. An editor left without datasets removes the block.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not a JPEG, PNG or TIFF, or is a BigTIFF.</exception>
    /// <exception cref="MetadataException">
    ///     The block read is over <paramref name="limits" />, or damaged, which an edit would lose; or the Photoshop resources
    ///     around it are.
    /// </exception>
    public static byte[] EditIptc(ReadOnlySpan<byte> file, Action<IptcEditor> edit, MetadataLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(edit);
        limits ??= MetadataLimits.Default;
        RequireIptcContainer(file, "Writing IPTC");
        var iptc = IptcReader.FromImage(file, limits);
        if (iptc is { IsDamaged: true })
            throw new MetadataException("The IPTC block is damaged; an edit would lose what could not be read.", MetadataError.Malformed);
        var editor = iptc is null ? new IptcEditor() : new IptcEditor(iptc);
        edit(editor);
        return ReplaceIptc(file, editor.ToBlock(), limits);
    }

    // The XMP to edit. Unlike reading, where a damaged packet is left out, a packet that is not XML is refused: an edit
    // would replace it, and a position in it could not be ruled out. So is a damaged extension, when its position matters.
    private static XmpData? XmpOf(ReadOnlySpan<byte> file, MetadataLimits? limits, bool extensionMatters = false)
    {
        limits ??= MetadataLimits.Default;
        var (main, parts) = EmbeddedXmp.Find(file, limits);
        if (main is null)
            return null;
        XmpReader.Read(main, limits);
        var xmp = XmpReader.FromImage(file, limits)!;
        if (extensionMatters && !xmp.HasExtendedPacket && xmp.Find(XmpNamespaces.Note, "HasExtendedXMP")?.Text is { } guid
            && parts.Any(p => p.Guid == guid))
            throw new MetadataException("The extended XMP packet is damaged, so whether it holds a position cannot be told.", MetadataError.Malformed);
        return xmp;
    }

    private static byte[] WriteXmp(ReadOnlySpan<byte> file, XmpEditor editor)
    {
        byte[]? extended = null;
        if (editor is { ExtendedChanged: true, Extended: { } document })
        {
            extended = XmpEditor.Serialize(document);
            editor.SetText(XmpNamespaces.Note, "HasExtendedXMP", XmpRewriter.Guid(extended));
        }

        var packet = editor.ToPacket();
        return Writable(file, "Writing XMP") switch
        {
            Container.Jpeg => XmpRewriter.Jpeg(file, packet, extended),
            Container.Png => XmpRewriter.Png(file, packet),
            Container.Tiff => TiffMetadataWriter.ReplaceXmp(file, packet, limits: null),
            _ => WebpRewriter.Write(file, exif: null, xmp: packet),
        };
    }

    // The container IPTC is written into: a JPEG, PNG or TIFF; a WebP is refused, IPTC having no place in it.
    private static Container RequireIptcContainer(ReadOnlySpan<byte> file, string what) => Writable(file, what) switch
    {
        Container.WebP => throw new NotSupportedException($"{what} is supported for JPEG, PNG and TIFF."),
        var container => container,
    };

    // The container EXIF and XMP are written into; any other format is refused, and so is a BigTIFF.
    private static Container Writable(ReadOnlySpan<byte> file, string what)
    {
        if (file.Length >= 2 && file[0] == 0xFF && file[1] == 0xD8)
            return Container.Jpeg;
        if (file.Length >= 8 && file[0] == 0x89 && file[1..].StartsWith("PNG"u8))
            return Container.Png;
        if (file.Length >= 12 && file.StartsWith("RIFF"u8) && file.Slice(8, 4).SequenceEqual("WEBP"u8))
            return Container.WebP;
        if (file.Length >= 8 && (file.StartsWith("II*\0"u8) || file.StartsWith("MM\0*"u8)))
            return Container.Tiff;
        if (TiffRewriter.IsBigTiff(file))
            throw new NotSupportedException($"{what} is not supported for BigTIFF.");
        throw new NotSupportedException($"{what} is supported for JPEG, PNG, WebP and TIFF.");
    }

    private enum Container
    {
        Jpeg,
        Png,
        WebP,
        Tiff,
    }
}
