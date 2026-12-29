using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     An image a document's pages draw, with its samples as the file holds them once the standard filters are undone: raw
///     samples, or the encoded image when the file keeps it encoded (a JPEG is embedded as a whole JPEG file).
/// </summary>
public sealed class PdfExtractedImage
{
    private readonly ReadOnlyMemory<byte>? _softMask;
    private readonly long _maxDecodedLength;
    private readonly bool _softMaskInData;

    internal PdfExtractedImage(int page, string name, PdfStream stream, PdfDocumentReader reader)
    {
        Page = page;
        Name = name;
        IsMask = stream["ImageMask"] is PdfBoolean { Value: true };
        Width = stream.IntegerOf("Width", 0);
        Height = stream.IntegerOf("Height", 0);
        BitsPerComponent = stream.IntegerOf("BitsPerComponent", IsMask ? 1 : 8);
        Data = stream.Decode();
        Filter = stream.ImageFilter;
        (ColorSpace, Components) = IsMask ? ("ImageMask", 1) : DescribeColorSpace(reader, reader.Resolve(stream["ColorSpace"]), 0);
        if (reader.Resolve(stream["SMask"]) is PdfStream mask && mask.ImageFilter is null
            && mask.IntegerOf("Width", 0) == Width && mask.IntegerOf("Height", 0) == Height && mask.IntegerOf("BitsPerComponent", 8) == 8)
            _softMask = mask.Decode(); // a mask of another size, depth or encoding would need resampling: the PNG stays opaque
        _softMaskInData = stream.IntegerOf("SMaskInData", 0) == 1;
        HasSoftMask = stream["SMask"] is not null || (Filter == "JPXDecode" && _softMaskInData);
        _maxDecodedLength = reader.Budget.Limits.MaxDecodedLength;
    }

    /// <summary>The page the image is first drawn on, from 1. An image drawn on several pages is listed once.</summary>
    public int Page { get; }

    /// <summary>The resource name the content draws it by.</summary>
    public string Name { get; }

    /// <summary>Width in samples, as the image dictionary states it.</summary>
    public int Width { get; }

    /// <summary>Height in samples, as the image dictionary states it.</summary>
    public int Height { get; }

    /// <summary>Bits per colour component: 1, 2, 4, 8 or 16.</summary>
    public int BitsPerComponent { get; }

    /// <summary>
    ///     The colour space family: <c>DeviceGray</c>, <c>DeviceRGB</c>, <c>DeviceCMYK</c>, <c>ICCBased</c>, <c>Indexed</c>,
    ///     <c>Separation</c>, <c>DeviceN</c>, <c>Lab</c>, <c>ImageMask</c> for a stencil mask, or <c>Unknown</c>.
    /// </summary>
    public string ColorSpace { get; }

    /// <summary>Colour components per sample, as far as the colour space says; 0 when it does not.</summary>
    public int Components { get; }

    /// <summary>Whether the image is a stencil mask: one bit per sample, painting the current colour where it is 0.</summary>
    public bool IsMask { get; }

    /// <summary>Whether the image has a soft mask, its transparency.</summary>
    public bool HasSoftMask { get; }

    /// <summary>
    ///     The image filter left on <see cref="Data" />: <c>DCTDecode</c> for a JPEG, <c>JPXDecode</c>; null for raw samples.
    ///     A <c>CCITTFaxDecode</c> or <c>JBIG2Decode</c> image is decoded: its samples are one bit each, 0 for black unless
    ///     the file says <c>BlackIs1</c> (CCITT only).
    /// </summary>
    public string? Filter { get; }

    /// <summary>Raw samples, each row padded to a whole byte as the file stores them, or the encoded image when <see cref="Filter" /> is set.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>The JPEG file as embedded, byte for byte, when the image is one; null otherwise.</summary>
    public ReadOnlyMemory<byte>? Jpeg => Filter == "DCTDecode" ? Data : (ReadOnlyMemory<byte>?)null; // a bare null would convert through byte[] to an empty memory

    /// <summary>
    ///     The image as a PNG: 8-bit gray and RGB samples (device, calibrated or ICC-based), 1-bit gray and stencil masks, and
    ///     JPEG and JPEG 2000 images through the managed decoders, with an 8-bit soft mask of the same size as alpha, or for a
    ///     JPEG 2000 image with <c>SMaskInData</c> its own opacity. Other colour spaces, depths and filters are an error that
    ///     says which; <see cref="Data" /> still holds the samples.
    /// </summary>
    public Result<byte[], PdfImageError> ToPng()
    {
        var decoded = ToPixels();
        if (!decoded.TryGetValue(out var pixels))
            return decoded.Error;
        using (pixels)
        {
            ApplySoftMask(pixels);
            using var output = new MemoryStream(pixels.Width * pixels.Height);
            PngEncoder.Write(pixels, output);
            return output.ToArray();
        }
    }

    private Result<PixelBuffer, PdfImageError> ToPixels()
    {
        if (Filter == "DCTDecode")
        {
            try
            {
                var (width, height) = JpegDecoder.Identify(Data.Span);
                if ((long)width * height * 4 > _maxDecodedLength)
                    return new PdfImageError { Reason = $"The JPEG is {width} x {height}, more than the file's decoded-length limit allows." };
                return JpegDecoder.Decode(Data);
            }
            catch (ImageDecodeException e)
            {
                return new PdfImageError { Reason = "The JPEG cannot be decoded: " + e.Message };
            }
        }

        if (Filter == "JPXDecode")
            return PdfJpxImage.ToPixels(Data, ColorSpace, Components, _softMaskInData, _maxDecodedLength);
        if (Filter is not null)
            return new PdfImageError { Reason = $"Images encoded with {Filter} are not decoded." };
        if (Width <= 0 || Height <= 0)
            return new PdfImageError { Reason = "The image has no size." };
        if ((long)Width * Height * 4 > _maxDecodedLength)
            return new PdfImageError { Reason = $"The image is {Width} x {Height}, more than the file's decoded-length limit allows." };
        if (BitsPerComponent == 8 && Components is 1 or 3 && ColorSpace is "DeviceGray" or "DeviceRGB" or "ICCBased" or "CalGray" or "CalRGB")
            return EightBit();
        if (BitsPerComponent == 1 && Components == 1 && ColorSpace is "DeviceGray" or "ImageMask")
            return OneBit();
        return new PdfImageError { Reason = $"A {BitsPerComponent}-bit {ColorSpace} image with {Components} components is not converted; read its samples from Data." };
    }

    private PixelBuffer EightBit()
    {
        var buffer = new PixelBuffer(Width, Height);
        var rgba = buffer.Pixels;
        var data = Data.Span;
        var stride = Width * Components;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var i = y * stride + x * Components;
                var o = (y * Width + x) * 4;
                if (i + Components > data.Length)
                    break; // samples the file lacks stay transparent black
                if (Components == 1)
                {
                    rgba[o] = rgba[o + 1] = rgba[o + 2] = data[i];
                }
                else
                {
                    rgba[o] = data[i];
                    rgba[o + 1] = data[i + 1];
                    rgba[o + 2] = data[i + 2];
                }

                rgba[o + 3] = 255;
            }
        }

        return buffer;
    }

    /// <summary>1 is white for gray; for a stencil mask 0 is the painted sample, black here, by the default decode.</summary>
    private PixelBuffer OneBit()
    {
        var buffer = new PixelBuffer(Width, Height);
        var rgba = buffer.Pixels;
        var data = Data.Span;
        var stride = (Width + 7) / 8;
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var i = y * stride + x / 8;
                var bit = i < data.Length ? (data[i] >> (7 - x % 8)) & 1 : 1;
                var value = (byte)(bit == 1 ? 255 : 0);
                var o = (y * Width + x) * 4;
                rgba[o] = rgba[o + 1] = rgba[o + 2] = value;
                rgba[o + 3] = 255;
            }
        }

        return buffer;
    }

    private void ApplySoftMask(PixelBuffer pixels)
    {
        if (_softMask is not { } mask || pixels.Width != Width || pixels.Height != Height)
            return;
        var alpha = mask.Span;
        var rgba = pixels.Pixels;
        var count = Math.Min(alpha.Length, Width * Height);
        for (var i = 0; i < count; i++)
            rgba[i * 4 + 3] = alpha[i];
    }

    private static (string Family, int Components) DescribeColorSpace(PdfDocumentReader reader, PdfObject? colorSpace, int depth)
    {
        switch (colorSpace)
        {
            case PdfName name:
                return name.Value switch
                {
                    "DeviceGray" or "G" => ("DeviceGray", 1),
                    "DeviceRGB" or "RGB" => ("DeviceRGB", 3),
                    "DeviceCMYK" or "CMYK" => ("DeviceCMYK", 4),
                    "CalGray" => ("CalGray", 1),
                    "CalRGB" => ("CalRGB", 3),
                    "Pattern" => ("Pattern", 0),
                    _ => (name.Value, 0),
                };
            case PdfArray { Count: > 0 } array when reader.Resolve(array[0]) is PdfName family:
                switch (family.Value)
                {
                    case "ICCBased":
                        return ("ICCBased", reader.Resolve(array.Count > 1 ? array[1] : null) is PdfStream profile ? profile.IntegerOf("N", 0) : 0);
                    case "CalRGB":
                        return ("CalRGB", 3);
                    case "CalGray":
                        return ("CalGray", 1);
                    case "Lab":
                        return ("Lab", 3);
                    case "Indexed" or "I":
                        return ("Indexed", 1);
                    case "Separation":
                        return ("Separation", 1);
                    case "DeviceN":
                        return ("DeviceN", reader.Resolve(array.Count > 1 ? array[1] : null) is PdfArray names ? names.Count : 0);
                    default:
                        return depth < 4 ? DescribeColorSpace(reader, family, depth + 1) : ("Unknown", 0);
                }

            default:
                return ("Unknown", 0);
        }
    }
}
