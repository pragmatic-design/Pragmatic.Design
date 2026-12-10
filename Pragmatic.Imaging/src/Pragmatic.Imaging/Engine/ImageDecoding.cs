using System.Runtime.Intrinsics;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Codecs.Bmp;
using Pragmatic.Imaging.Codecs.Color;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Tiff;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Metadata;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Imaging.Codecs.WebP;

namespace Pragmatic.Imaging.Engine;

/// <summary>
///     Reads a file with the engine that handles it: PNG, JPEG, WebP, BMP, GIF, TIFF, ICO, TGA, PNM and QOI with the managed core, AVIF
///     with the native library, its size read from its container by the managed core. Every JPEG goes to the managed decoder: a lossless or hierarchical one, the only kinds
///     it refuses, the native library does not read either. A JPEG or PNG is returned the way it is
///     shown, its EXIF orientation applied whichever engine decoded it, and <see cref="Identify" /> reports that size,
///     so the limits are checked against the image that will exist. A WebP is returned as stored, its EXIF chunk not
///     read, as the native library returned it, and so are a BMP and a GIF, which have no orientation to apply, and a
///     TIFF, whose orientation tag the native library did not apply either.
/// </summary>
internal static class ImageDecoding
{
    /// <summary>The size and format from the header alone. The bytes may be the start of the file.</summary>
    public static ImageInfo Identify(ReadOnlySpan<byte> data)
    {
        var format = FormatSniffer.Detect(data);
        if (format == ImageFormat.Unknown)
            return NativeCodec.Identify(data);

        (int Width, int Height) size;
        try
        {
            size = format switch
            {
                ImageFormat.Png => PngDecoder.Identify(data),
                ImageFormat.WebP => WebPDecoder.Identify(data),
                ImageFormat.Bmp => BmpDecoder.Identify(data),
                ImageFormat.Gif => GifDecoder.Identify(data),
                ImageFormat.Tiff => TiffDecoder.Identify(data),
                ImageFormat.Ico => IcoDecoder.Identify(data),
                ImageFormat.Tga => TgaDecoder.Identify(data),
                ImageFormat.Pnm => PnmDecoder.Identify(data),
                ImageFormat.Qoi => QoiDecoder.Identify(data),
                ImageFormat.Svg => SvgDecoder.Identify(data),
                ImageFormat.Avif => AvifContainer.Identify(data),
                _ => JpegDecoder.Identify(data),
            };
        }
        catch (ImageDecodeException e)
        {
            throw Failed(e);
        }

        // Only a PNG or a JPEG carries an orientation this module applies.
        if (format is not (ImageFormat.Png or ImageFormat.Jpeg))
            return new ImageInfo((uint)size.Width, (uint)size.Height, format);
        return ExifOrientation.SwapsAxes(ExifOrientation.Read(data))
            ? new ImageInfo((uint)size.Height, (uint)size.Width, format)
            : new ImageInfo((uint)size.Width, (uint)size.Height, format);
    }

    /// <summary>Decodes the whole file. <paramref name="format" /> is what <see cref="Identify" /> answered.</summary>
    /// <param name="data">The file.</param>
    /// <param name="format">What <see cref="Identify" /> answered.</param>
    /// <param name="options">
    ///     Whether an embedded profile converts the pixels to sRGB or stays with them, and the intent and black-point
    ///     compensation it converts with.
    /// </param>
    /// <param name="kept">The profile left with the pixels, when <paramref name="options" /> keep it; null otherwise.</param>
    /// <param name="jpegScale">
    ///     The DCT reduction a JPEG the managed decoder reads is decoded at, as stored, before its orientation is applied. Every other
    ///     file is decoded at its own size.
    /// </param>
    public static PixelBuffer Decode(ReadOnlyMemory<byte> data, ImageFormat format, ImagingOptions options, out IccProfile? kept,
        JpegScale jpegScale = JpegScale.Full)
    {
        kept = null;
        var span = data.Span;
        PixelBuffer image;
        IccProfile? profile = null;
        var intent = IntentMapping.ToIcc(options.RenderingIntent);
        SrgbMatrixTransform8? toSrgb = null;
        var convertedWhileDecoding = false;
        Vector128<float>[]? tables = null;
        try
        {
            // A JPEG's profile is read first: a CMYK one describes the inks, which are decoded as such and converted through it,
            // where without one the file reads as an uncalibrated Adobe file.
            if (format == ImageFormat.Jpeg)
            {
                profile = EmbeddedProfiles.FromJpeg(span);
                if (profile is not null && SrgbCmykConversion.Converts(profile, intent) && JpegDecoder.HasFourComponents(span))
                    return ExifOrientation.Apply(ConvertedInks(data, profile, intent, options.BlackPointCompensation, jpegScale), ExifOrientation.Read(span));
                // A matrix/TRC profile converts each row as the decoder writes it, the bytes the whole-image conversion below gives (#1053).
                if (profile is not null && !Keeps(options, profile, PixelFormat.Rgba8) && SrgbConversion.ConvertsRgba8Rows(profile, intent))
                {
                    tables = SrgbMatrixTransform8.RentTables();
                    convertedWhileDecoding = SrgbConversion.TryRgba8Transform(profile, intent, options.BlackPointCompensation, tables, out toSrgb);
                }
            }

            image = format switch
            {
                ImageFormat.Png => PngDecoder.Decode(data),
                ImageFormat.Jpeg => JpegDecoder.DecodeToSrgb(data, jpegScale, toSrgb),
                ImageFormat.WebP => WebPDecoder.Decode(span),
                ImageFormat.Bmp => BmpDecoder.Decode(span),
                ImageFormat.Gif => GifDecoder.Decode(span),
                ImageFormat.Tiff => TiffDecoder.Decode(data),
                ImageFormat.Ico => IcoDecoder.Decode(data),
                ImageFormat.Tga => TgaDecoder.Decode(span),
                ImageFormat.Pnm => PnmDecoder.Decode(span),
                ImageFormat.Qoi => QoiDecoder.Decode(span),
                ImageFormat.Svg => SvgDecoder.Decode(span),
                _ => NativeCodec.Decode(span),
            };
        }
        catch (ImageDecodeException e)
        {
            throw Failed(e);
        }
        catch (InvalidDataException e)
        {
            // The PNG decoder inflates through ZLibStream, which reports corrupt deflate data this way.
            throw Failed(e);
        }
        finally
        {
            if (tables is not null)
                SrgbMatrixTransform8.Return(tables);
        }

        if (format is not (ImageFormat.Png or ImageFormat.Jpeg))
            return image;
        try
        {
            if (format == ImageFormat.Png)
                profile = EmbeddedProfiles.FromPng(span);
            if (profile is not null && Keeps(options, profile, image.Format))
                kept = profile;
            else if (profile is not null && !convertedWhileDecoding)
                // The colours the profile describes, as sRGB: what every operation and encoder after the load assumes.
                SrgbConversion.Convert(image, profile, intent, options.BlackPointCompensation);
        }
        catch (ImageDecodeException e)
        {
            image.Dispose();
            throw Failed(e);
        }

        return ExifOrientation.Apply(image, ExifOrientation.Read(span));
    }

    // A four-component JPEG's inks through its CMYK profile, at the scale asked for.
    private static PixelBuffer ConvertedInks(ReadOnlyMemory<byte> data, IccProfile profile, IccRenderingIntent intent, bool blackPointCompensation,
        JpegScale scale)
    {
        var image = JpegDecoder.DecodeInks(data, scale);
        try
        {
            SrgbCmykConversion.Convert(image, profile, intent, blackPointCompensation);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     Whether the profile stays with pixels of <paramref name="format" /> instead of converting them: asked for, and an RGB profile on
    ///     colour pixels, which a JPEG or PNG encoder can write back. A CMYK profile describes inks, which a load converts to sRGB, or an
    ///     RGB one on a grey PNG pixels that are not there.
    /// </summary>
    internal static bool Keeps(ImagingOptions options, IccProfile profile, PixelFormat format) =>
        options.ColorProfile == ColorProfileHandling.Keep && profile.ColorSpace == "RGB " && format is not (PixelFormat.Gray8 or PixelFormat.Gray16);

    /// <summary>The core reports a file it cannot read with its own exception; callers of this module get the module's.</summary>
    internal static ImagingException Failed(Exception e) => new(e.Message, e, ImagingError.DecodeFailed);
}
