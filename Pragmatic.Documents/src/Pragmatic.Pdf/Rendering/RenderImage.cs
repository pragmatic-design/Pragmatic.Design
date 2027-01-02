using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Rendering;

/// <summary>
///     An image XObject or inline image (ISO 32000-1 §8.9) as 8-bit RGBA ready to draw: raw samples in any device or indexed
///     space, a JPEG or JPEG 2000 through the managed decoders, a stencil mask in the fill colour, and its transparency from
///     a soft mask, a stencil mask or a colour key. Null when the image cannot be drawn: no size, a size past the file's
///     decoded-length limit, a space or encoding not handled, data that does not decode. A viewer leaves such an image out
///     and draws the rest of the page.
/// </summary>
internal static class RenderImage
{
    public static PixelBuffer? Decode(PdfDocumentReader reader, PdfStream image, PdfDictionary? resources, Rgba fill)
    {
        var width = image.IntegerOf("Width", 0);
        var height = image.IntegerOf("Height", 0);
        var limit = reader.Budget.Limits.MaxDecodedLength;
        if (width <= 0 || height <= 0 || (long)width * height * 4 > limit)
            return null;

        try
        {
            if (reader.Resolve(image["ImageMask"] ?? image["IM"]) is PdfBoolean { Value: true })
                return Stencil(reader, image, width, height, fill);

            var pixels = Colours(reader, image, resources, width, height, limit);
            if (pixels is null)
                return null;
            ApplyMask(reader, image, pixels, limit);
            return pixels;
        }
        catch (ImageDecodeException)
        {
            return null;
        }
        catch (PdfReadException)
        {
            return null; // a filter this reader does not know, or data damaged past it: the image is left out, the page goes on
        }
    }

    private static PixelBuffer Stencil(PdfDocumentReader reader, PdfStream image, int width, int height, Rgba fill)
    {
        var coverage = ImageSamples.Coverage(reader, image, image.Decode().Span, width, height, stencil: true)!;
        var buffer = new PixelBuffer(width, height);
        var pixels = buffer.Pixels;
        for (var i = 0; i < coverage.Length; i++)
            (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2], pixels[i * 4 + 3]) = (fill.R, fill.G, fill.B, coverage[i]);
        return buffer;
    }

    private static PixelBuffer? Colours(PdfDocumentReader reader, PdfStream image, PdfDictionary? resources, int width, int height, long limit)
    {
        var data = image.Decode();
        var space = RenderColourSpace.Resolve(reader, image["ColorSpace"] ?? image["CS"], resources);
        switch (image.ImageFilter)
        {
            case "DCTDecode" or "DCT":
                var (jpegWidth, jpegHeight) = JpegDecoder.Identify(data.Span);
                if ((long)jpegWidth * jpegHeight * 4 > limit)
                    return null;
                if (space?.Profile is not { } profile)
                    return Rgba8(JpegDecoder.Decode(data));
                // In an ICC-based space the samples are the profile's: a CMYK one's inks, decoded as inks, convert through
                // its table, a grey or RGB one's levels through its curves.
                var device = space.Kind == RenderColourSpaceKind.Cmyk ? JpegDecoder.DecodeInks(data, JpegScale.Full) : Rgba8(JpegDecoder.Decode(data));
                profile.ConvertImage(device, default);
                return device;
            case "JPXDecode":
                var family = space?.Kind switch
                {
                    null => "Unknown",
                    RenderColourSpaceKind.Gray => "DeviceGray",
                    RenderColourSpaceKind.Rgb => "DeviceRGB",
                    RenderColourSpaceKind.Cmyk => "DeviceCMYK",
                    _ => "Indexed",
                };
                var decoded = PdfJpxImage.ToPixels(data, family, space?.Components ?? 0, image.IntegerOf("SMaskInData", 0) == 1, limit);
                return decoded.IsSuccess ? decoded.Value : null;
            default:
                return space is null ? null : ImageSamples.ToRgba(reader, image, data.Span, space, width, height);
        }
    }

    // The 8-bit RGBA form of a decoded image, the decoded one given back when it is another.
    private static PixelBuffer Rgba8(PixelBuffer decoded)
    {
        var rgba = PixelConversion.ToRgba8(decoded);
        if (!ReferenceEquals(rgba, decoded))
            decoded.Dispose();
        return rgba;
    }

    // A soft mask's grey, or a stencil mask's painted samples, multiplied into the alpha; a mask of another size is read at
    // the nearest of its samples.
    private static void ApplyMask(PdfDocumentReader reader, PdfStream image, PixelBuffer pixels, long limit)
    {
        var stencil = false;
        if (reader.Resolve(image["SMask"]) is not PdfStream mask)
        {
            if (reader.Resolve(image["Mask"]) is not PdfStream stencilMask)
                return;
            mask = stencilMask;
            stencil = true;
        }

        var width = mask.IntegerOf("Width", 0);
        var height = mask.IntegerOf("Height", 0);
        if (width <= 0 || height <= 0 || (long)width * height > limit)
            return;
        var coverage = mask.ImageFilter is null
            ? ImageSamples.Coverage(reader, mask, mask.Decode().Span, width, height, stencil)
            : stencil ? null : DecodedCoverage(reader, mask, ref width, ref height, limit);
        if (coverage is null)
            return;

        for (var y = 0; y < pixels.Height; y++)
        {
            var row = pixels.Row(y);
            var my = (int)((long)y * height / pixels.Height);
            for (var x = 0; x < pixels.Width; x++)
            {
                var mx = (int)((long)x * width / pixels.Width);
                var alpha = row[x * 4 + 3] * coverage[my * width + mx];
                row[x * 4 + 3] = (byte)((alpha + 127) / 255);
            }
        }
    }

    // A soft mask coded as a JPEG or JPEG 2000 (§11.6.5.2 allows any image filter): its grey, through the mask's /Decode,
    // at the size the codec gives, which the caller then samples as it samples a mask of any other size.
    private static byte[]? DecodedCoverage(PdfDocumentReader reader, PdfStream mask, ref int width, ref int height, long limit)
    {
        using var decoded = Colours(reader, mask, null, width, height, limit);
        if (decoded is null)
            return null;
        var (low, high) = (0f, 1f);
        if (reader.Get<PdfArray>(mask, "Decode") is { Count: >= 2 } d && reader.Resolve(d[0]) is PdfNumber d0 && reader.Resolve(d[1]) is PdfNumber d1)
            (low, high) = ((float)d0.Value, (float)d1.Value);

        (width, height) = (decoded.Width, decoded.Height);
        var coverage = new byte[width * height];
        var pixels = decoded.Pixels;
        for (var i = 0; i < coverage.Length; i++)
            coverage[i] = (byte)Math.Clamp((int)MathF.Round((low + pixels[i * 4] / 255f * (high - low)) * 255f), 0, 255);
        return coverage;
    }
}
