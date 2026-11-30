using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Metadata;

namespace Pragmatic.Imaging;

/// <summary>
/// What an image file says about itself, read without decoding its pixels: today its EXIF, from a JPEG, PNG, WebP or
/// TIFF. A JPEG's or PNG's EXIF can be edited, its GPS removed, and its metadata stripped to a declared set, all without
/// re-encoding. XMP and IPTC follow (#985).
/// </summary>
/// <example>
/// <code>
/// var exif = ImageMetadata.Read(upload).Exif;
/// if (exif?.Gps is { } where)
///     Console.WriteLine($"taken at {where.Latitude}, {where.Longitude}");
/// </code>
/// </example>
public sealed class ImageMetadata
{
    private ImageMetadata(ExifData? exif) => Exif = exif;

    /// <summary>The EXIF block, or null when the file carries none.</summary>
    public ExifData? Exif { get; }

    /// <summary>Reads the metadata of an encoded image.</summary>
    /// <param name="data">The file's bytes.</param>
    /// <param name="options"><see cref="ImagingOptions.MaxInputBytes"/> applies to <paramref name="data"/>. Defaults to <see cref="ImagingOptions.Default"/>.</param>
    /// <param name="limits">Bounds on the EXIF block. Defaults to <see cref="ExifLimits.Default"/>.</param>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.InvalidMetadata"/> for a block over the limits or one that loops;
    /// <see cref="ImagingError.DecodeFailed"/> for a container too damaged to find it in.
    /// </exception>
    public static ImageMetadata Read(ReadOnlySpan<byte> data, ImagingOptions? options = null, ExifLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        try
        {
            return new ImageMetadata(ExifReader.FromImage(data, limits));
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    /// <summary>
    /// Changes the EXIF of a JPEG or PNG without re-encoding it: the compressed image data and every other segment or
    /// chunk are copied byte for byte. The editor holds every tag the file carries; one left empty removes the block.
    /// </summary>
    /// <example>
    /// <code>
    /// var signed = ImageMetadata.EditExif(photo, exif => exif
    ///     .SetText(ExifIfd.Image, ExifTags.Artist, "Ada Lovelace")
    ///     .SetText(ExifIfd.Image, ExifTags.Copyright, "(c) 2026 Ada Lovelace"));
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG or PNG;
    /// <see cref="ImagingError.InvalidMetadata"/> for a block over the limits, one that loops, or one written too large for a JPEG segment;
    /// <see cref="ImagingError.DecodeFailed"/> for a damaged container.
    /// </exception>
    public static byte[] EditExif(
        ReadOnlySpan<byte> data, Action<ExifEditor> edit, ImagingOptions? options = null, ExifLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireJpegOrPng(data);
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
    /// Removes the EXIF GPS directory of a JPEG or PNG, every other tag kept, without re-encoding it. A file without one
    /// comes back unchanged. A position written in XMP is not reached yet.
    /// </summary>
    /// <exception cref="ImagingException">As for <see cref="EditExif"/>.</exception>
    public static byte[] RemoveGps(ReadOnlySpan<byte> data, ImagingOptions? options = null, ExifLimits? limits = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        RequireJpegOrPng(data);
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
    /// Removes the metadata of a JPEG or PNG except what <paramref name="keep"/> names, without re-encoding it. EXIF tags
    /// kept are written alone in a new EXIF block; XMP always goes. What the image needs to decode and show right stays.
    /// </summary>
    /// <example>
    /// <code>
    /// // A public upload: upright, credited, and nothing about where or with what.
    /// var clean = ImageMetadata.Strip(upload, KeptMetadata.Orientation | KeptMetadata.Copyright | KeptMetadata.ColourProfile);
    /// </code>
    /// </example>
    /// <exception cref="ImagingException">
    /// <see cref="ImagingError.UnsupportedFormat"/> for a format other than JPEG or PNG; <see cref="ImagingError.DecodeFailed"/>
    /// for a damaged container. A hostile EXIF block is removed, not refused.
    /// </exception>
    public static byte[] Strip(ReadOnlySpan<byte> data, KeptMetadata keep, ImagingOptions? options = null)
    {
        (options ?? ImagingOptions.Default).ValidateInput(data.Length);
        var jpeg = RequireJpegOrPng(data);
        try
        {
            return jpeg ? MetadataStripper.StripJpeg(data, keep) : MetadataStripper.StripPng(data, keep);
        }
        catch (Exception e) when (Translate(e) is { } translated)
        {
            throw translated;
        }
    }

    // Whether the file is a JPEG (else a PNG); any other format is refused before anything is read.
    private static bool RequireJpegOrPng(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xD8)
            return true;
        if (data.Length >= 8 && data[0] == 0x89 && data[1..].StartsWith("PNG"u8))
            return false;
        throw new ImagingException("Writing metadata is supported for JPEG and PNG.", ImagingError.UnsupportedFormat);
    }

    private static ImagingException? Translate(Exception e) => e switch
    {
        MetadataException => new ImagingException(e.Message, e, ImagingError.InvalidMetadata),
        ImageDecodeException => new ImagingException(e.Message, e, ImagingError.DecodeFailed),
        _ => null,
    };
}
