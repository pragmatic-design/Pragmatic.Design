using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Metadata;

namespace Pragmatic.Imaging;

/// <summary>
/// What an image file says about itself, read without decoding its pixels: today its EXIF, from a JPEG, PNG, WebP or
/// TIFF. XMP and IPTC follow (#985).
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
        catch (MetadataException e)
        {
            throw new ImagingException(e.Message, e, ImagingError.InvalidMetadata);
        }
        catch (ImageDecodeException e)
        {
            throw new ImagingException(e.Message, e, ImagingError.DecodeFailed);
        }
    }
}
