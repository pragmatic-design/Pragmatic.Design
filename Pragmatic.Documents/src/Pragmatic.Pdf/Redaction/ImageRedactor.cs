using System.Globalization;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Pdf.Extraction;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     The pixels of an image under an area: overwritten with the area's fill (white without one) wherever a pixel overlaps
///     it, and the image written again, in RGB. A JPEG stays a JPEG, at a quality that keeps what is outside the areas as it
///     looked; anything else is written as samples, with a soft mask when it has transparency; a stencil mask stays a stencil
///     mask, not painting where it was redacted. The check decodes an image and finds the pixels inside an area not all filled.
/// </summary>
internal static class ImageRedactor
{
    private const int JpegQuality = 92;

    // How far a re-encoded JPEG may stray from the fill, and how many pixels in from the edge of an area the check starts,
    // past the block edge where the content outside rings into the fill.
    private const int JpegTolerance = 48;
    private const int JpegInset = 2;

    private static readonly string[] KeptKeys = ["Interpolate", "Intent", "OC", "StructParent", "Mask"];

    /// <summary>The image written again with the pixels under the areas overwritten; null when its samples cannot be decoded.</summary>
    public static PdfReference? Redact(RedactionContext context, PdfStream image, PdfDictionary? resources, bool inline, in PdfMatrix ctm)
    {
        var source = new PdfExtractedImage(context.Page, "", image, context.Reader, resources, inline);
        if (!ctm.TryInvert(out var inverse) || !source.ToPixels().TryGetValue(out var pixels))
            return null;
        using (pixels)
        {
            if (source.SoftMaskApplies)
                source.ApplySoftMask(pixels);
            foreach (var area in context.Areas)
            {
                var (red, green, blue) = source.IsMask || area.Fill is not { } fill ? ((byte)255, (byte)255, (byte)255) : (fill.Red, fill.Green, fill.Blue);
                foreach (var (x, y) in Under(area.Bounds, pixels.Width, pixels.Height, ctm, inverse, inset: 0, centre: false))
                {
                    var at = (y * pixels.Width + x) * 4;
                    pixels.Pixels[at] = red;
                    pixels.Pixels[at + 1] = green;
                    pixels.Pixels[at + 2] = blue;
                    pixels.Pixels[at + 3] = 255;
                }
            }

            var dictionary = new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image").Set("Width", pixels.Width).Set("Height", pixels.Height);
            foreach (var key in KeptKeys)
            {
                if (image[key] is { } value && !(key == "Mask" && value is PdfArray)) // a colour key is in the alpha now
                    dictionary.Set(key, value);
            }

            var update = context.Update!;
            if (source.IsMask)
                return update.AddStream(dictionary.Set("ImageMask", PdfBoolean.True).Set("BitsPerComponent", 1), Stencil(pixels));
            dictionary.Set("ColorSpace", "DeviceRGB").Set("BitsPerComponent", 8);
            if (Alpha(pixels) is { } alpha)
            {
                dictionary.Set("SMask", update.AddStream(new PdfDictionary().Set("Type", "XObject").Set("Subtype", "Image")
                    .Set("Width", pixels.Width).Set("Height", pixels.Height).Set("ColorSpace", "DeviceGray").Set("BitsPerComponent", 8), alpha));
            }
            else if (source.HasSoftMask && image["SMask"] is { } untouched)
            {
                dictionary.Set("SMask", untouched); // a mask of another size, not read as alpha, kept as it was
            }

            if (source.Filter != "DCTDecode")
                return update.AddStream(dictionary, Rgb(pixels));
            using var jpeg = new MemoryStream();
            JpegEncoder.Write(pixels, jpeg, JpegQuality);
            return update.AddStream(dictionary.Set("Filter", "DCTDecode"), jpeg.ToArray());
        }
    }

    /// <summary>Reports an image some of whose pixels inside an area are not the fill, or which cannot be decoded to tell.</summary>
    public static void Check(RedactionContext context, PdfStream image, PdfDictionary? resources, bool inline, in PdfMatrix ctm)
    {
        var source = new PdfExtractedImage(context.Page, "", image, context.Reader, resources, inline);
        if (!ctm.TryInvert(out var inverse))
            return;
        if (!source.ToPixels().TryGetValue(out var pixels))
        {
            context.Leftover("an image under an area whose samples cannot be decoded to check");
            return;
        }

        using (pixels)
        {
            var jpeg = source.Filter == "DCTDecode";
            var tolerance = jpeg ? JpegTolerance : 0;
            foreach (var area in context.Areas)
            {
                var (red, green, blue) = source.IsMask || area.Fill is not { } fill ? ((byte)255, (byte)255, (byte)255) : (fill.Red, fill.Green, fill.Blue);
                var wrong = 0;
                foreach (var (x, y) in Under(area.Bounds, pixels.Width, pixels.Height, ctm, inverse, jpeg ? JpegInset : 0, centre: true))
                {
                    var at = (y * pixels.Width + x) * 4;
                    if (Math.Abs(pixels.Pixels[at] - red) > tolerance || Math.Abs(pixels.Pixels[at + 1] - green) > tolerance || Math.Abs(pixels.Pixels[at + 2] - blue) > tolerance)
                        wrong++;
                }

                if (wrong > 0)
                    context.Leftover(string.Create(CultureInfo.InvariantCulture, $"{wrong} pixels of a {pixels.Width} x {pixels.Height} image inside an area are not its fill"));
            }
        }
    }

    /// <summary>
    ///     The pixels of a <paramref name="width" /> by <paramref name="height" /> image drawn with <paramref name="ctm" /> that
    ///     overlap <paramref name="area" />, or with <paramref name="centre" /> those whose centre lies in it. An inset asks for
    ///     the pixels that are that many pixels in from its edge on every side.
    /// </summary>
    private static IEnumerable<(int X, int Y)> Under(PdfRectangle area, int width, int height, PdfMatrix ctm, PdfMatrix inverse, int inset, bool centre)
    {
        // The area in the image's unit square, row 0 at the top, to bound the pixels worth testing.
        var unit = RedactionGeometry.Map(inverse, area);
        var x0 = Math.Clamp((int)Math.Floor(unit.Left * width), 0, width);
        var x1 = Math.Clamp((int)Math.Ceiling(unit.Right * width), 0, width);
        var y0 = Math.Clamp((int)Math.Floor((1 - unit.Top) * height), 0, height);
        var y1 = Math.Clamp((int)Math.Ceiling((1 - unit.Bottom) * height), 0, height);
        for (var y = y0; y < y1; y++)
        {
            for (var x = x0; x < x1; x++)
            {
                var pixel = new PdfRectangle((x - inset) / (double)width, 1 - (y + 1 + inset) / (double)height, (x + 1 + inset) / (double)width, 1 - (y - inset) / (double)height);
                var placed = RedactionGeometry.Map(ctm, pixel);
                var hit = centre || inset > 0
                    ? RedactionGeometry.Inside(area, inset > 0 ? placed : Centre(placed))
                    : RedactionGeometry.Overlaps(area, placed);
                if (hit)
                    yield return (x, y);
            }
        }
    }

    private static PdfRectangle Centre(in PdfRectangle r)
    {
        var x = (r.Left + r.Right) / 2;
        var y = (r.Bottom + r.Top) / 2;
        return new PdfRectangle(x, y, x, y);
    }

    private static byte[] Rgb(PixelBuffer pixels)
    {
        var rgba = pixels.Pixels;
        var rgb = new byte[pixels.Width * pixels.Height * 3];
        for (int i = 0, j = 0; j < rgb.Length; i += 4, j += 3)
        {
            rgb[j] = rgba[i];
            rgb[j + 1] = rgba[i + 1];
            rgb[j + 2] = rgba[i + 2];
        }

        return rgb;
    }

    /// <summary>The alpha as a gray image; null when every pixel is opaque.</summary>
    private static byte[]? Alpha(PixelBuffer pixels)
    {
        var rgba = pixels.Pixels;
        var alpha = new byte[pixels.Width * pixels.Height];
        var opaque = true;
        for (var i = 0; i < alpha.Length; i++)
        {
            alpha[i] = rgba[i * 4 + 3];
            opaque &= alpha[i] == 255;
        }

        return opaque ? null : alpha;
    }

    /// <summary>A stencil mask of one bit a pixel, rows padded to a byte: 0 paints (its default decode), where the pixel is dark.</summary>
    private static byte[] Stencil(PixelBuffer pixels)
    {
        var stride = (pixels.Width + 7) / 8;
        var bits = new byte[stride * pixels.Height];
        var rgba = pixels.Pixels;
        for (var y = 0; y < pixels.Height; y++)
        {
            for (var x = 0; x < pixels.Width; x++)
            {
                if (rgba[(y * pixels.Width + x) * 4] >= 128)
                    bits[y * stride + x / 8] |= (byte)(0x80 >> (x % 8));
            }
        }

        return bits;
    }
}
