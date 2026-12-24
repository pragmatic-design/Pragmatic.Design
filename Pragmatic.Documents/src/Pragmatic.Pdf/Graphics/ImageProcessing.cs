using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.Transforms;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Graphics;

/// <summary>
///     Decides how an image goes into the file: as it is, when the PDF can decode it and it is small
///     enough; decoded, resampled and re-encoded otherwise, through the managed imaging library. An
///     interlaced PNG is decoded (the PDF has no Adam7); a JPEG is decoded at the scale that covers the
///     target size, which costs a fraction of the full decode's memory.
/// </summary>
internal static class ImageProcessing
{
    public static PdfImage Prepare(ReadOnlyMemory<byte> bytes, int maxDimension, byte quality)
    {
        var span = bytes.Span;
        var isPng = span.Length >= 8 && span[0] == 0x89 && span[1] == (byte)'P';
        var isJpeg = span.Length >= 4 && span[0] == 0xFF && span[1] == 0xD8;
        if (!isPng && !isJpeg)
            throw new PdfImageException("The image is neither a PNG nor a JPEG.");

        var interlaced = isPng && span.Length > 28 && span[28] != 0;
        if (!interlaced)
        {
            var passthrough = PdfImage.Open(span);
            if (maxDimension <= 0 || Math.Max(passthrough.Width, passthrough.Height) <= maxDimension)
                return passthrough;
            if (passthrough.ColorSpace is PdfName { Value: "DeviceCMYK" })
                return passthrough; // the decoder takes grey and YCbCr JPEGs; a CMYK one stays as it is
        }

        using var decoded = Decode(span, isPng, maxDimension);
        var (width, height) = maxDimension > 0 ? FitBox.Fit(decoded.Width, decoded.Height, maxDimension, maxDimension) : (decoded.Width, decoded.Height);
        if (width == decoded.Width && height == decoded.Height)
            return Encode(decoded, isJpeg, quality);
        using var resized = Resampler.Resize(decoded, width, height);
        return Encode(resized, isJpeg, quality);
    }

    private static PixelBuffer Decode(ReadOnlySpan<byte> bytes, bool isPng, int maxDimension)
    {
        try
        {
            if (isPng)
                return PngDecoder.Decode(bytes.ToArray());
            var header = JpegImage.Parse(bytes);
            var scale = maxDimension > 0 ? JpegDecoder.ScaleToCover(header.Width, header.Height, maxDimension, maxDimension) : JpegScale.Full;
            return JpegDecoder.Decode(bytes.ToArray(), scale);
        }
        catch (ImageDecodeException error)
        {
            throw new PdfImageException("The image cannot be decoded: " + error.Message);
        }
    }

    /// <summary>A JPEG source goes back out as a JPEG at the quality asked; a PNG source stays lossless, as raw samples the writer deflates, with its alpha as a soft mask.</summary>
    private static PdfImage Encode(PixelBuffer image, bool asJpeg, byte quality)
    {
        if (asJpeg)
        {
            using var output = new MemoryStream(image.Width * image.Height / 4);
            JpegEncoder.Write(image, output, Math.Clamp(quality, (byte)1, (byte)100));
            return JpegImage.Parse(output.ToArray());
        }

        return new DecodedImage(image);
    }
}
