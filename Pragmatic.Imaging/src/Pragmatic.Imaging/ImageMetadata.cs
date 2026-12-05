using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Metadata;

namespace Pragmatic.Imaging;

/// <summary>
/// What an image file says about itself, read without decoding its pixels: its EXIF and XMP, from a JPEG, PNG, WebP,
/// TIFF or AVIF, and its IPTC-IIM, from a JPEG, PNG or TIFF. A JPEG's, PNG's or WebP's EXIF and XMP, and a JPEG's or PNG's IPTC,
/// can be edited, its position removed, and its metadata stripped to a declared set, all without re-encoding.
/// </summary>
/// <example>
/// <code>
/// var metadata = ImageMetadata.Read(upload);
/// if (metadata.Exif?.Gps is { } where)
///     Console.WriteLine($"taken at {where.Latitude}, {where.Longitude}");
/// Console.WriteLine($"{metadata.Xmp?.Title} by {string.Join(", ", metadata.Xmp?.Creators ?? [])}");
/// </code>
/// </example>
public sealed class ImageMetadata
{
    private ImageMetadata(ExifData? exif, XmpData? xmp, IptcData? iptc)
    {
        Exif = exif;
        Xmp = xmp;
        Iptc = iptc;
    }

    /// <summary>The EXIF block, or null when the file carries none.</summary>
    public ExifData? Exif { get; }

    /// <summary>The XMP packet, with a JPEG's extended packet, or null when the file carries none.</summary>
    public XmpData? Xmp { get; }

    /// <summary>The IPTC-IIM block, from a JPEG, PNG or TIFF, or null when the file carries none.</summary>
    public IptcData? Iptc { get; }

    /// <summary>Reads the metadata of an encoded image.</summary>
    /// <param name="data">The file's bytes.</param>
    /// <param name="options"><see cref="ImagingOptions.MaxInputBytes"/> applies to <paramref name="data"/>. Defaults to <see cref="ImagingOptions.Default"/>.</param>
    /// <param name="limits">Bounds on the EXIF block and the XMP packet. Defaults to <see cref="MetadataLimits.Default"/>.</param>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.InvalidMetadata"/> for a block over the limits, an EXIF block that loops, or an XMP packet that
    /// nests too deep or declares a DTD; <see cref="ImagingError.DecodeFailed"/> for a container too damaged to find them in.
    /// A damaged block is read as far as it goes: an XMP packet that is not well-formed XML gives a null <see cref="Xmp"/>.
    /// </exception>
    public static ImageMetadata Read(ReadOnlySpan<byte> data, ImagingOptions? options = null, MetadataLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        try
        {
            return new ImageMetadata(ExifReader.FromImage(data, limits), XmpReader.FromImage(data, limits), IptcReader.FromImage(data, limits));
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Changes the EXIF of a JPEG, PNG or WebP without re-encoding it: the compressed image data and every other segment
    /// or chunk are copied byte for byte. The editor holds every tag the file carries; one left empty removes the block.
    /// </summary>
    /// <example>
    /// <code>
    /// var signed = ImageMetadata.EditExif(photo, exif => exif
    ///     .SetText(ExifIfd.Image, ExifTags.Artist, "Ada Lovelace")
    ///     .SetText(ExifIfd.Image, ExifTags.Copyright, "(c) 2026 Ada Lovelace"));
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG, PNG or WebP;
    /// <see cref="ImagingError.InvalidMetadata"/> for a block over the limits, one that loops, or one written too large for a JPEG segment;
    /// <see cref="ImagingError.DecodeFailed"/> for a damaged container.
    /// </exception>
    public static byte[] EditExif(
        ReadOnlySpan<byte> data, Action<ExifEditor> edit, ImagingOptions? options = null, MetadataLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireWritable(data);
        try
        {
            return MetadataWriter.EditExif(data, edit, limits);
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Changes the XMP of a JPEG, PNG or WebP without re-encoding it: the editor holds the packet the file carries, or a
    /// new one, and every property it is not told to change comes out as it went in. A JPEG's extended packet is kept.
    /// </summary>
    /// <example>
    /// <code>
    /// var captioned = ImageMetadata.EditXmp(photo, xmp => xmp
    ///     .SetAlternative(XmpNamespaces.DublinCore, "title", "Harbour at dawn")
    ///     .SetBag(XmpNamespaces.DublinCore, "subject", ["harbour", "dawn"]));
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG, PNG or WebP;
    /// <see cref="ImagingError.InvalidMetadata"/> for a packet over the limits, hostile, or not XML (an edit would lose it),
    /// or one written too large for a JPEG segment; <see cref="ImagingError.DecodeFailed"/> for a damaged container.
    /// </exception>
    public static byte[] EditXmp(
        ReadOnlySpan<byte> data, Action<XmpEditor> edit, ImagingOptions? options = null, MetadataLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireWritable(data);
        try
        {
            return MetadataWriter.EditXmp(data, edit, limits);
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Changes the IPTC-IIM of a JPEG or PNG without re-encoding it: the editor holds every dataset the file carries, and a
    /// JPEG's other Photoshop resources are kept. Text that Windows-1252 cannot hold makes the block UTF-8, declared.
    /// </summary>
    /// <example>
    /// <code>
    /// var filed = ImageMetadata.EditIptc(photo, iptc => iptc
    ///     .SetText(120, "Harbour at dawn")              // the caption
    ///     .SetTexts(25, ["harbour", "dawn"]));          // the keywords
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG or PNG;
    /// <see cref="ImagingError.InvalidMetadata"/> for a block over the limits, or a damaged block or Photoshop resources an
    /// edit would lose; <see cref="ImagingError.DecodeFailed"/> for a damaged container.
    /// </exception>
    public static byte[] EditIptc(
        ReadOnlySpan<byte> data, Action<IptcEditor> edit, ImagingOptions? options = null, MetadataLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireJpegOrPng(data);
        try
        {
            return MetadataWriter.EditIptc(data, edit, limits);
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Removes the position a JPEG, PNG or WebP carries, without re-encoding it: the EXIF GPS directory, and every XMP property
    /// or structure field named <c>GPS…</c>, a JPEG's extended packet included. Everything else is kept, and a file without
    /// a position comes back unchanged.
    /// </summary>
    /// <exception cref="ImagingException">
    /// As for <see cref="EditExif"/>; and <see cref="ImagingError.InvalidMetadata"/> for an XMP packet, or extension, that
    /// is not XML, since a position in it could not be ruled out: <see cref="Strip"/> removes it whole.
    /// </exception>
    public static byte[] RemoveGps(ReadOnlySpan<byte> data, ImagingOptions? options = null, MetadataLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireWritable(data);
        try
        {
            return MetadataWriter.RemoveGps(data, limits);
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Removes the metadata of a JPEG, PNG or WebP except what <paramref name="keep"/> names, without re-encoding it. EXIF
    /// tags kept are written alone in a new EXIF block; XMP always goes. What the image needs to decode and show right stays.
    /// </summary>
    /// <example>
    /// <code>
    /// // A public upload: upright, credited, and nothing about where or with what.
    /// var clean = ImageMetadata.Strip(upload, KeptMetadata.Orientation | KeptMetadata.Copyright | KeptMetadata.ColourProfile);
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG, PNG or WebP;
    /// <see cref="ImagingError.DecodeFailed"/> for a damaged container. A hostile EXIF block is removed, not refused.
    /// </exception>
    public static byte[] Strip(ReadOnlySpan<byte> data, KeptMetadata keep, ImagingOptions? options = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        var format = RequireWritable(data);
        try
        {
            return format switch
            {
                ImageFormat.Jpeg => MetadataStripper.StripJpeg(data, keep),
                ImageFormat.Png => MetadataStripper.StripPng(data, keep),
                _ => MetadataStripper.StripWebp(data, keep),
            };
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    // Whether the file is a JPEG (else a PNG); any other format is refused before anything is read.
    private static bool RequireJpegOrPng(ReadOnlySpan<byte> data) => RequireWritable(data) switch
    {
        ImageFormat.Jpeg => true,
        ImageFormat.Png => false,
        _ => throw new ImagingException("Writing IPTC is supported for JPEG and PNG.", ImagingError.UnsupportedFormat),
    };

    // The format EXIF and XMP are written into: a JPEG, PNG or WebP; any other is refused before anything is read.
    private static ImageFormat RequireWritable(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xD8)
            return ImageFormat.Jpeg;
        if (data.Length >= 8 && data[0] == 0x89 && data[1..].StartsWith("PNG"u8))
            return ImageFormat.Png;
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8))
            return ImageFormat.WebP;
        throw new ImagingException("Writing metadata is supported for JPEG, PNG and WebP.", ImagingError.UnsupportedFormat);
    }

    private static ImagingException? Translate(Exception e) => e switch
    {
        MetadataException => new ImagingException(e.Message, e, ImagingError.InvalidMetadata),
        ImageDecodeException => new ImagingException(e.Message, e, ImagingError.DecodeFailed),
        _ => null,
    };
}
