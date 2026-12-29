using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg2000;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     A <c>JPXDecode</c> image as 8-bit RGBA (ISO 32000-1 §7.4.9): the colour space of the image dictionary, when it has
///     one, in place of the JPEG 2000 file's; the file's opacity as alpha only under <c>SMaskInData</c> 1, and ignored
///     otherwise.
/// </summary>
internal static class PdfJpxImage
{
    /// <param name="data">The JPEG 2000 file or codestream as embedded.</param>
    /// <param name="colorSpace">The colour space family of the image dictionary, <c>Unknown</c> when it has none.</param>
    /// <param name="components">The components that colour space has.</param>
    /// <param name="softMaskInData">Whether the image's opacity is its soft mask.</param>
    /// <param name="maxDecodedLength">The bytes the decoded image may take, at 4 a pixel.</param>
    public static Result<PixelBuffer, PdfImageError> ToPixels(ReadOnlyMemory<byte> data, string colorSpace, int components, bool softMaskInData,
        long maxDecodedLength)
    {
        try
        {
            var (width, height) = Jpeg2000Decoder.Identify(data.Span);
            if ((long)width * height * 4 > maxDecodedLength)
                return new PdfImageError { Reason = $"The JPEG 2000 image is {width} x {height}, more than the file's decoded-length limit allows." };
            // The image built below shares these components: disposing this one gives their samples back for both.
            using var decoded = Jpeg2000Decoder.Decode(data, maxDecodedLength / 4);
            var space = colorSpace switch
            {
                "Unknown" => decoded.ColourSpace,
                "DeviceGray" or "CalGray" => Jpeg2000ColourSpace.Greyscale,
                "DeviceRGB" or "CalRGB" => Jpeg2000ColourSpace.Srgb,
                "DeviceCMYK" => Jpeg2000ColourSpace.Cmyk,
                "ICCBased" when components is 1 or 3 or 4 => components switch
                {
                    1 => Jpeg2000ColourSpace.Greyscale,
                    3 => Jpeg2000ColourSpace.Srgb,
                    _ => Jpeg2000ColourSpace.Cmyk,
                },
                _ => (Jpeg2000ColourSpace?)null,
            };
            if (space is not { } chosen)
                return new PdfImageError { Reason = $"A JPEG 2000 image in {colorSpace} is not converted; read the file from Data." };

            var image = new Jpeg2000Image(decoded.Width, decoded.Height, [.. decoded.Components])
            {
                X0 = decoded.X0,
                Y0 = decoded.Y0,
                ColourSpace = chosen,
                Opacity = softMaskInData ? decoded.Opacity : -1,
                IsPremultiplied = decoded.IsPremultiplied,
            };
            var pixels = Jpeg2000Pixels.ToPixelBuffer(image);
            var rgba = PixelConversion.ToRgba8(pixels);
            // ToRgba8 hands back the same buffer when it is already 8-bit RGBA, and a new one, leaving this one to dispose, otherwise.
            if (!ReferenceEquals(rgba, pixels))
                pixels.Dispose();
            return rgba;
        }
        catch (ImageDecodeException e)
        {
            return new PdfImageError { Reason = "The JPEG 2000 image cannot be decoded: " + e.Message };
        }
    }
}
