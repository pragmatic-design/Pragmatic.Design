using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("SkiaSharp")]
public class SkiaSharpCodecs
{
    private const string Library = SkiaPixels.Name;

    [Fact, Feature("Decode", "JPEG, baseline")]
    public void Skia_Decodes_JpegBaseline() => Cells.Decodes(Library, Format.Jpeg, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "JPEG, progressive")]
    public void Skia_Decodes_JpegProgressive() => Cells.Decodes(Library, Format.JpegProgressive, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "PNG, 8-bit RGBA")]
    public void Skia_Decodes_PngRgba() => Cells.Decodes(Library, Format.Png, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, 16-bit")]
    public void Skia_Decodes_Png16() => Cells.Decodes(Library, Format.Png16, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, indexed")]
    public void Skia_Decodes_PngIndexed() => Cells.Decodes(Library, Format.PngPalette, Sources.Paletted, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, grey")]
    public void Skia_Decodes_PngGrey() => Cells.Decodes(Library, Format.PngGrey, Sources.Grey, exact: true, Decode);

    [Fact, Feature("Decode", "WebP, lossless")]
    public void Skia_Decodes_WebPLossless() => Cells.Decodes(Library, Format.WebPLossless, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "WebP, lossy")]
    public void Skia_Decodes_WebPLossy() => Cells.Decodes(Library, Format.WebPLossy, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "GIF")]
    public void Skia_Decodes_Gif() => Cells.Decodes(Library, Format.Gif, Sources.Paletted, exact: true, Decode);

    [Fact, Feature("Decode", "BMP")]
    public void Skia_Decodes_Bmp() => Cells.Decodes(Library, Format.Bmp, Sources.Photo, exact: true, Decode);

    [Fact, Feature("Decode", "TIFF", Refused = true)]
    public void Skia_Refuses_Decoding_Tiff() =>
        Expect.That(SkiaPixels.Decode(Reference.Encode(Sources.Photo, Format.Tiff, Library)) is null, "SkiaSharp read a TIFF.");

    [Fact, Feature("Decode", "AVIF", Refused = true)]
    public void Skia_Refuses_Decoding_Avif() =>
        Expect.That(SkiaPixels.Decode(Reference.Encode(Sources.Photo, Format.Avif, Library)) is null, "SkiaSharp read an AVIF.");

    [Fact, Feature("Encode", "JPEG")]
    public void Skia_Encodes_Jpeg() => Cells.Encodes(Library, "JPEG", Sources.Photo, exact: false, s => Encode(s, SKEncodedImageFormat.Jpeg));

    [Fact, Feature("Encode", "PNG")]
    public void Skia_Encodes_Png() => Cells.Encodes(Library, "PNG", Sources.Translucent, exact: true, s => Encode(s, SKEncodedImageFormat.Png));

    [Fact, Feature("Encode", "WebP, lossless")]
    public void Skia_Encodes_WebPLossless() => Cells.Encodes(Library, "WebP lossless", Sources.Translucent, exact: true, s =>
    {
        using var bitmap = SkiaPixels.From(s);
        using var pixmap = bitmap.PeekPixels();
        using var data = pixmap.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 75))
            ?? throw new InvalidOperationException("SkiaSharp did not encode a lossless WebP.");
        return data.ToArray();
    });

    [Fact, Feature("Encode", "WebP, lossy")]
    public void Skia_Encodes_WebPLossy() => Cells.Encodes(Library, "WebP lossy", Sources.Photo, exact: false, s => Encode(s, SKEncodedImageFormat.Webp));

    [Fact, Feature("Encode", "GIF", Refused = true)]
    public void Skia_Refuses_Encoding_Gif() => Refuses(SKEncodedImageFormat.Gif);

    [Fact, Feature("Encode", "BMP", Refused = true)]
    public void Skia_Refuses_Encoding_Bmp() => Refuses(SKEncodedImageFormat.Bmp);

    [Fact, Feature("Encode", "AVIF", Refused = true)]
    public void Skia_Refuses_Encoding_Avif() => Refuses(SKEncodedImageFormat.Avif);

    // SkiaSharp's Encode returns no data for a kind it has no encoder for.
    private static void Refuses(SKEncodedImageFormat format)
    {
        using var bitmap = SkiaPixels.From(Sources.Photo);
        Expect.That(SkiaPixels.Encode(bitmap, format) is null, $"SkiaSharp wrote {format}.");
    }

    private static RgbaImage Decode(byte[] file) =>
        SkiaPixels.Decode(file) ?? throw new InvalidOperationException("SkiaSharp did not decode the file.");

    private static byte[] Encode(RgbaImage source, SKEncodedImageFormat format)
    {
        using var bitmap = SkiaPixels.From(source);
        return SkiaPixels.Encode(bitmap, format) ?? throw new InvalidOperationException($"SkiaSharp did not encode {format}.");
    }
}
