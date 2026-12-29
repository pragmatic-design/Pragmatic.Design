using System.IO.Compression;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Codecs.Bmp;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Tiff;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Imaging.Codecs.WebP;

namespace Pragmatic.Imaging.Engine;

/// <summary>
///     Writes an image with the managed core: PNG, JPEG, WebP, BMP, GIF, TIFF, ICO, TGA, PNM, QOI and AVIF, straight into the
///     output.
/// </summary>
internal static class ImageEncoding
{
    /// <summary>The deflate level of a PNG this module writes: zlib's level 2.</summary>
    /// <remarks>
    ///     The smallest file still faster than the native library was (#1176). On the benchmarks' 2 MP PNG round trip, level 1 wrote
    ///     2.88 MB in 27 ms, level 2 writes 1.88 MB in 36 ms, level 3 1.72 MB in 46 ms, and the native library 3.43 MB in 88 ms;
    ///     on the coffee photograph, level 3 took as long as the native library and level 2 two thirds of it. SkiaSharp's default
    ///     writes 1.83 MB and 506 KB for the same two images, against level 2's 1.88 MB and 460 KB. Optimal (level 6) writes
    ///     1.61 MB in twice the native library's time.
    /// </remarks>
    internal static ZLibCompressionOptions PngCompression => new() { CompressionLevel = 2 };

    // A BMP, GIF, TIFF, ICO, TGA or QOI encoder refuses an image too large for its format with an ArgumentException; this module's
    // callers got the native library's ImagingException for it, and still do.
    private static void Sized(Action encode) => Sized(() =>
    {
        encode();
        return true;
    });

    private static T Sized<T>(Func<T> encode)
    {
        try
        {
            return encode();
        }
        catch (ArgumentException e)
        {
            throw new ImagingException(e.Message, e, ImagingError.EncodeFailed);
        }
    }

    /// <summary>Writes <paramref name="image" /> to <paramref name="output" />. <paramref name="quality" /> is JPEG's, lossy WebP's and AVIF's.</summary>
    /// <param name="image">The pixels.</param>
    /// <param name="format">The format to write.</param>
    /// <param name="quality">JPEG's, 1 to 100, and lossy WebP's and AVIF's, 0 to 100.</param>
    /// <param name="output">Where the file goes.</param>
    /// <param name="kept">
    ///     The profile the pixels are in, or null for sRGB. A JPEG or PNG carries it; any other format is written from a copy
    ///     converted to sRGB with the load's intent.
    /// </param>
    public static void Encode(PixelBuffer image, ImageFormat format, byte quality, Stream output, KeptProfile? kept = null)
    {
        if (kept is { } k && format is not (ImageFormat.Png or ImageFormat.Jpeg))
        {
            using var srgb = InSrgb(image, k);
            Encode(srgb ?? image, format, quality, output);
            return;
        }

        var profile = kept?.Profile;
        switch (format)
        {
            case ImageFormat.Png when profile is null:
                PngEncoder.Write(image, output, PngCompression);
                return;
            case ImageFormat.Png:
                // A profile the encoder cannot carry (the wrong colour space) is refused like an image too large.
                Sized(() => PngEncoder.Write(image, output, PngCompression, profile));
                return;
            case ImageFormat.Jpeg when profile is null:
                JpegEncoder.Write(image, output, quality);
                return;
            case ImageFormat.Jpeg:
                // A profile over 255 segments is refused like an image too large.
                Sized(() => JpegEncoder.Write(image, output, quality, profile: profile));
                return;
            case ImageFormat.WebP:
                // Lossy at the quality, as SkiaSharp and libwebp write it (#1176); lossless is EncodeWebP's to ask for.
                WebPEncoder.EncodeLossy(image, output, quality);
                return;
            case ImageFormat.Bmp:
                Sized(() => BmpEncoder.Write(image, output));
                return;
            case ImageFormat.Gif:
                Sized(() => GifEncoder.Write(image, output));
                return;
            case ImageFormat.Tiff:
                Sized(() => TiffEncoder.Write(image, output));
                return;
            case ImageFormat.Ico:
                Sized(() => IcoEncoder.Write(image, output));
                return;
            case ImageFormat.Tga:
                Sized(() => TgaEncoder.Write(image, output));
                return;
            case ImageFormat.Pnm:
                PnmEncoder.Write(image, output);
                return;
            case ImageFormat.Qoi:
                Sized(() => QoiEncoder.Write(image, output));
                return;
            case ImageFormat.Avif:
                // A quality above 100 is refused as lossy WebP refuses it, with the encoder's ArgumentOutOfRangeException.
                output.Write(AvifEncoder.Encode(image, quality));
                return;
            case ImageFormat.Unknown:
                throw new ImagingException("Cannot encode to an unknown format.", ImagingError.UnsupportedFormat);
            case ImageFormat.Svg:
                throw new ImagingException("SVG is read, not written: a vector drawing is not made from pixels.", ImagingError.UnsupportedFormat);
            case ImageFormat.Jpeg2000:
                throw new ImagingException("JPEG 2000 is read, not written: this library has no JPEG 2000 encoder.", ImagingError.UnsupportedFormat);
            default:
                throw new ImagingException($"{format} is not an image format.", ImagingError.UnsupportedFormat);
        }
    }

    /// <summary>The WebP file of <paramref name="image" />, lossless or, at <paramref name="quality" />, lossy.</summary>
    /// <remarks>Pixels in a <paramref name="kept" /> profile are written from a copy converted to sRGB: this encoder writes no <c>ICCP</c> chunk.</remarks>
    public static byte[] EncodeWebP(PixelBuffer image, WebPEncoding encoding, byte quality, CompressionLevel level, KeptProfile? kept = null)
    {
        using var srgb = kept is { } k ? InSrgb(image, k) : null;
        image = srgb ?? image;
        return encoding switch
        {
            WebPEncoding.Lossless => WebPEncoder.EncodeLossless(image, level),
            WebPEncoding.Lossy => WebPEncoder.EncodeLossy(image, quality),
            _ => throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Not a WebP encoding."),
        };
    }

    public static void EncodeWebP(PixelBuffer image, WebPEncoding encoding, byte quality, CompressionLevel level, Stream output, KeptProfile? kept = null)
    {
        using var srgb = kept is { } k ? InSrgb(image, k) : null;
        image = srgb ?? image;
        switch (encoding)
        {
            case WebPEncoding.Lossless:
                WebPEncoder.EncodeLossless(image, output, level);
                return;
            case WebPEncoding.Lossy:
                WebPEncoder.EncodeLossy(image, output, quality);
                return;
            default:
                throw new ArgumentOutOfRangeException(nameof(encoding), encoding, "Not a WebP encoding.");
        }
    }

    /// <summary>
    ///     The indexed PNG of <paramref name="image" />, with the <paramref name="kept" /> profile embedded: a load keeps only an
    ///     RGB profile, the one kind a palette image carries.
    /// </summary>
    public static void EncodePng8(PixelBuffer image, bool dither, Stream output, KeptProfile? kept = null) =>
        Png8Encoder.Write(image, output, dither, profile: kept?.Profile);

    public static byte[] Encode(PixelBuffer image, ImageFormat format, byte quality, KeptProfile? kept = null)
    {
        if (kept is { } k && format is not (ImageFormat.Png or ImageFormat.Jpeg))
        {
            using var srgb = InSrgb(image, k);
            return Encode(srgb ?? image, format, quality);
        }

        // The WebP and PNG encoders know their size once they have written: one array, without a stream growing.
        if (format == ImageFormat.Png && kept?.Profile is { } profile)
            // A profile the encoder cannot carry (the wrong colour space) is refused like an image too large.
            return Sized(() => PngEncoder.Encode(image, PngCompression, profile));
        if (format == ImageFormat.Png)
            return PngEncoder.Encode(image, PngCompression);
        if (format == ImageFormat.WebP)
            return WebPEncoder.EncodeLossy(image, quality);
        if (format == ImageFormat.Bmp)
            return Sized(() => BmpEncoder.Encode(image));
        if (format == ImageFormat.Gif)
            return Sized(() => GifEncoder.Encode(image));
        if (format == ImageFormat.Tiff)
            return Sized(() => TiffEncoder.Encode(image));
        if (format == ImageFormat.Avif)
            return AvifEncoder.Encode(image, quality);

        using var output = new MemoryStream();
        Encode(image, format, quality, output, kept);
        return output.ToArray();
    }

    /// <summary>
    ///     A copy of <paramref name="image" /> converted from the kept profile to sRGB with the load's intent, for a format
    ///     that cannot carry the profile; null when the profile has no conversion here (neither a table nor a matrix/TRC
    ///     model) and the pixels go as stored.
    /// </summary>
    private static PixelBuffer? InSrgb(PixelBuffer image, KeptProfile kept)
    {
        var profile = kept.Profile;
        if (profile.MatrixShaper is null && !profile.HasLookupTable)
            return null;
        var copy = new PixelBuffer(image.Width, image.Height, image.Format);
        image.Pixels.CopyTo(copy.Pixels);
        SrgbConversion.Convert(copy, profile, kept.Intent, kept.BlackPointCompensation);
        return copy;
    }
}
