using System.Buffers.Binary;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Graphics;

/// <summary>A JPEG as a PDF image: the file as it is, with <c>DCTDecode</c>; only its header is read, for the size and the colour model.</summary>
internal sealed class JpegImage : PdfImage
{
    private JpegImage(int width, int height)
        : base(width, height)
    {
    }

    public static JpegImage Parse(ReadOnlySpan<byte> jpeg)
    {
        var offset = 2;
        var adobeInverted = false;
        while (offset + 4 <= jpeg.Length)
        {
            if (jpeg[offset] != 0xFF)
                throw new PdfImageException("The JPEG has a marker out of place.");
            var marker = jpeg[offset + 1];
            if (marker == 0xD8 || marker is >= 0xD0 and <= 0xD7 || marker == 0x01 || marker == 0xFF)
            {
                offset += marker == 0xFF ? 1 : 2;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(offset + 2)..]);
            if (marker == 0xEE && length >= 12 && jpeg.Slice(offset + 4, 5).SequenceEqual("Adobe"u8))
                adobeInverted = true; // Adobe APP14: CMYK samples are stored inverted
            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 or 0xC5 or 0xC6 or 0xC7 or 0xC9 or 0xCA or 0xCB or 0xCD or 0xCE or 0xCF)
            {
                if (offset + 10 > jpeg.Length)
                    throw new PdfImageException("The JPEG frame header is truncated.");
                var precision = jpeg[offset + 4];
                var height = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(offset + 5)..]);
                var width = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(offset + 7)..]);
                var components = jpeg[offset + 9];
                if (width == 0 || height == 0)
                    throw new PdfImageException("The JPEG declares an empty image.");
                var image = new JpegImage(width, height)
                {
                    BitsPerComponent = precision,
                    ColorSpace = new PdfName(components switch { 1 => "DeviceGray", 3 => "DeviceRGB", 4 => "DeviceCMYK", _ => throw new PdfImageException($"A JPEG with {components} components is not supported.") }),
                    Data = jpeg.ToArray(),
                    Filter = "DCTDecode",
                };
                if (components == 4 && adobeInverted)
                    image.Decode = PdfArray.OfNumbers(1, 0, 1, 0, 1, 0, 1, 0);
                return image;
            }

            if (marker == 0xDA)
                break; // start of scan without a frame header before it
            offset += 2 + length;
        }

        throw new PdfImageException("The JPEG has no frame header.");
    }
}
