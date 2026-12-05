using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("Pragmatic.Imaging")]
public class PragmaticImagingCodecs
{
    private const string Library = PragmaticPixels.Name;

    [Fact, Feature("Decode", "JPEG, baseline")]
    public void Pragmatic_Decodes_JpegBaseline() => Cells.Decodes(Library, Format.Jpeg, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "JPEG, progressive")]
    public void Pragmatic_Decodes_JpegProgressive() => Cells.Decodes(Library, Format.JpegProgressive, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "PNG, 8-bit RGBA")]
    public void Pragmatic_Decodes_PngRgba() => Cells.Decodes(Library, Format.Png, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, 16-bit")]
    public void Pragmatic_Decodes_Png16() => Cells.Decodes(Library, Format.Png16, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, indexed")]
    public void Pragmatic_Decodes_PngIndexed() => Cells.Decodes(Library, Format.PngPalette, Sources.Paletted, exact: true, Decode);

    [Fact, Feature("Decode", "PNG, grey")]
    public void Pragmatic_Decodes_PngGrey() => Cells.Decodes(Library, Format.PngGrey, Sources.Grey, exact: true, Decode);

    [Fact, Feature("Decode", "WebP, lossless")]
    public void Pragmatic_Decodes_WebPLossless() => Cells.Decodes(Library, Format.WebPLossless, Sources.Translucent, exact: true, Decode);

    [Fact, Feature("Decode", "WebP, lossy")]
    public void Pragmatic_Decodes_WebPLossy() => Cells.Decodes(Library, Format.WebPLossy, Sources.Photo, exact: false, Decode);

    [Fact, Feature("Decode", "GIF")]
    public void Pragmatic_Decodes_Gif() => Cells.Decodes(Library, Format.Gif, Sources.Paletted, exact: true, Decode);

    [Fact, Feature("Decode", "BMP")]
    public void Pragmatic_Decodes_Bmp() => Cells.Decodes(Library, Format.Bmp, Sources.Photo, exact: true, Decode);

    [Fact, Feature("Decode", "TIFF")]
    public void Pragmatic_Decodes_Tiff() => Cells.Decodes(Library, Format.Tiff, Sources.Photo, exact: true, Decode);

    [Fact, Feature("Decode", "AVIF", Refused = true)]
    public void Pragmatic_Refuses_Decoding_Avif()
    {
        var file = Reference.Encode(Sources.Photo, Format.Avif, Library);
        var refused = Assert.Throws<ImagingException>(() => ImagePipeline.Load(file));
        Expect.That(refused.Message.Contains("Avif is not supported", StringComparison.Ordinal), refused.Message);
    }

    [Fact, Feature("Encode", "JPEG")]
    public void Pragmatic_Encodes_Jpeg() => Cells.Encodes(Library, "JPEG", Sources.Photo, exact: false, s => Encode(s, ImageFormat.Jpeg));

    [Fact, Feature("Encode", "PNG")]
    public void Pragmatic_Encodes_Png() => Cells.Encodes(Library, "PNG", Sources.Translucent, exact: true, s => Encode(s, ImageFormat.Png));

    [Fact, Feature("Encode", "WebP, lossless")]
    public void Pragmatic_Encodes_WebPLossless() => Cells.Encodes(Library, "WebP lossless", Sources.Translucent, exact: true, s => Encode(s, ImageFormat.WebP));

    [Fact, Feature("Encode", "WebP, lossy")]
    public void Pragmatic_Encodes_WebPLossy() => Cells.Encodes(Library, "WebP lossy", Sources.Photo, exact: false, s =>
    {
        using var pipeline = PragmaticPixels.From(s);
        return pipeline.EncodeWebP(WebPEncoding.Lossy, 90);
    });

    [Fact, Feature("Encode", "GIF")]
    public void Pragmatic_Encodes_Gif() => Cells.Encodes(Library, "GIF", Sources.Paletted, exact: true, s => Encode(s, ImageFormat.Gif));

    [Fact, Feature("Encode", "BMP")]
    public void Pragmatic_Encodes_Bmp() => Cells.Encodes(Library, "BMP", Sources.Photo, exact: true, s => Encode(s, ImageFormat.Bmp));

    [Fact, Feature("Encode", "TIFF")]
    public void Pragmatic_Encodes_Tiff() => Cells.Encodes(Library, "TIFF", Sources.Photo, exact: true, s => Encode(s, ImageFormat.Tiff));

    [Fact, Feature("Encode", "AVIF")]
    public void Pragmatic_Encodes_Avif() => Cells.Encodes(Library, "AVIF", Sources.Photo, exact: false, s => Encode(s, ImageFormat.Avif));

    private static RgbaImage Decode(byte[] file)
    {
        using var pipeline = ImagePipeline.Load(file);
        return PragmaticPixels.To(pipeline);
    }

    private static byte[] Encode(RgbaImage source, ImageFormat format)
    {
        using var pipeline = PragmaticPixels.From(source);
        return pipeline.Encode(format, 90);
    }
}
