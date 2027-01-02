using System.Buffers.Binary;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Pdf.Graphics;

/// <summary>
///     An image ready to be written as an XObject: its samples (as the file holds them, or decoded),
///     the filter that encodes them, and an optional soft mask. Parsed once per distinct source and
///     written once per document.
/// </summary>
internal abstract class PdfImage
{
    protected PdfImage(int width, int height)
    {
        Width = width;
        Height = height;
    }

    public int Width { get; }

    public int Height { get; }

    public int BitsPerComponent { get; protected set; } = 8;

    public PdfObject ColorSpace { get; protected set; } = new PdfName("DeviceRGB");

    /// <summary>The sample data as the stream holds it: already encoded when <see cref="Filter" /> is set, raw otherwise.</summary>
    public byte[] Data { get; protected set; } = [];

    /// <summary>The filter the data is already encoded with (<c>FlateDecode</c>, <c>DCTDecode</c>), or null for raw samples the writer compresses.</summary>
    public string? Filter { get; protected set; }

    public PdfDictionary? DecodeParms { get; protected set; }

    /// <summary>A <c>/Decode</c> array, for a CMYK JPEG written inverted by Adobe tools.</summary>
    public PdfArray? Decode { get; protected set; }

    /// <summary>8-bit alpha samples, one per pixel, written as a separate soft-mask image.</summary>
    public byte[]? SoftMask { get; protected set; }

    /// <summary>A colour-key mask: sample ranges that are transparent.</summary>
    public PdfArray? ColorKeyMask { get; protected set; }

    /// <summary>Opens a PNG or a JPEG, told apart by their signatures.</summary>
    public static PdfImage Open(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == (byte)'P')
            return PngImage.Parse(bytes);
        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xD8)
            return JpegImage.Parse(bytes);
        throw new PdfImageException("The image is neither a PNG nor a JPEG.");
    }

    /// <summary>
    ///     Writes the image (and its soft mask) and returns the XObject's reference; <paramref name="rgbSpace" />, when given,
    ///     stands for DeviceRGB, the palette's base included, as a file whose output intent is not RGB needs.
    /// </summary>
    public PdfReference Write(IPdfObjectWriter file, PdfObject? rgbSpace = null)
    {
        PdfReference? mask = null;
        if (SoftMask is { } alpha)
        {
            mask = file.WriteStream(new PdfDictionary()
                .Set("Type", "XObject")
                .Set("Subtype", "Image")
                .Set("Width", Width)
                .Set("Height", Height)
                .Set("ColorSpace", "DeviceGray")
                .Set("BitsPerComponent", 8), alpha);
        }

        var dictionary = new PdfDictionary()
            .Set("Type", "XObject")
            .Set("Subtype", "Image")
            .Set("Width", Width)
            .Set("Height", Height)
            .Set("ColorSpace", rgbSpace is null ? ColorSpace : WithRgb(ColorSpace, rgbSpace))
            .Set("BitsPerComponent", BitsPerComponent);
        if (DecodeParms is { } parms)
            dictionary.Set("DecodeParms", parms);
        if (Decode is { } decode)
            dictionary.Set("Decode", decode);
        if (mask is { } maskReference)
            dictionary.Set("SMask", maskReference);
        if (ColorKeyMask is { } key)
            dictionary.Set("Mask", key);

        if (Filter is { } filter)
        {
            dictionary.Set("Filter", filter);
            return file.WriteStream(dictionary, Data, PdfCompression.None);
        }

        return file.WriteStream(dictionary, Data);
    }

    private static PdfObject WithRgb(PdfObject space, PdfObject rgb) => space switch
    {
        PdfName { Value: "DeviceRGB" } => rgb,
        PdfArray { Count: 4 } indexed when indexed[0] is PdfName { Value: "Indexed" } && indexed[1] is PdfName { Value: "DeviceRGB" }
            => new PdfArray(indexed[0], rgb, indexed[2], indexed[3]),
        _ => space,
    };
}
