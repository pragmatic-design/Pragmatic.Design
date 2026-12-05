using NetVips;
using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("NetVips")]
public class NetVipsCodecs
{
    private const string Library = VipsPixels.Name;

    [Fact, Feature("Decode", "JPEG, baseline")]
    public void Vips_Decodes_JpegBaseline() => Cells.Decodes(Library, Format.Jpeg, Sources.Photo, exact: false, VipsPixels.Decode);

    [Fact, Feature("Decode", "JPEG, progressive")]
    public void Vips_Decodes_JpegProgressive() => Cells.Decodes(Library, Format.JpegProgressive, Sources.Photo, exact: false, VipsPixels.Decode);

    [Fact, Feature("Decode", "PNG, 8-bit RGBA")]
    public void Vips_Decodes_PngRgba() => Cells.Decodes(Library, Format.Png, Sources.Translucent, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "PNG, 16-bit")]
    public void Vips_Decodes_Png16() => Cells.Decodes(Library, Format.Png16, Sources.Translucent, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "PNG, indexed")]
    public void Vips_Decodes_PngIndexed() => Cells.Decodes(Library, Format.PngPalette, Sources.Paletted, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "PNG, grey")]
    public void Vips_Decodes_PngGrey() => Cells.Decodes(Library, Format.PngGrey, Sources.Grey, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "WebP, lossless")]
    public void Vips_Decodes_WebPLossless() => Cells.Decodes(Library, Format.WebPLossless, Sources.Translucent, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "WebP, lossy")]
    public void Vips_Decodes_WebPLossy() => Cells.Decodes(Library, Format.WebPLossy, Sources.Photo, exact: false, VipsPixels.Decode);

    [Fact, Feature("Decode", "GIF")]
    public void Vips_Decodes_Gif() => Cells.Decodes(Library, Format.Gif, Sources.Paletted, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "BMP", Refused = true)]
    public void Vips_Refuses_Decoding_Bmp()
    {
        var file = Reference.Encode(Sources.Photo, Format.Bmp, Library);
        var refused = Assert.Throws<VipsException>(() => VipsPixels.Decode(file));
        Expect.That(refused.Message.Contains("not in a known format", StringComparison.Ordinal), refused.Message);
    }

    [Fact, Feature("Decode", "TIFF")]
    public void Vips_Decodes_Tiff() => Cells.Decodes(Library, Format.Tiff, Sources.Photo, exact: true, VipsPixels.Decode);

    [Fact, Feature("Decode", "AVIF")]
    public void Vips_Decodes_Avif() => Cells.Decodes(Library, Format.Avif, Sources.Photo, exact: false, VipsPixels.Decode);

    [Fact, Feature("Encode", "JPEG")]
    public void Vips_Encodes_Jpeg() => Cells.Encodes(Library, "JPEG", Sources.Photo, exact: false, s => Encode(s, Format.Jpeg));

    [Fact, Feature("Encode", "PNG")]
    public void Vips_Encodes_Png() => Cells.Encodes(Library, "PNG", Sources.Translucent, exact: true, s => Encode(s, Format.Png));

    [Fact, Feature("Encode", "WebP, lossless")]
    public void Vips_Encodes_WebPLossless() => Cells.Encodes(Library, "WebP lossless", Sources.Translucent, exact: true, s => Encode(s, Format.WebPLossless));

    [Fact, Feature("Encode", "WebP, lossy")]
    public void Vips_Encodes_WebPLossy() => Cells.Encodes(Library, "WebP lossy", Sources.Photo, exact: false, s => Encode(s, Format.WebPLossy));

    [Fact, Feature("Encode", "GIF")]
    public void Vips_Encodes_Gif() => Cells.Encodes(Library, "GIF", Sources.Paletted, exact: true, s => Encode(s, Format.Gif));

    [Fact, Feature("Encode", "TIFF")]
    public void Vips_Encodes_Tiff() => Cells.Encodes(Library, "TIFF", Sources.Photo, exact: true, s => Encode(s, Format.Tiff));

    [Fact, Feature("Encode", "AVIF")]
    public void Vips_Encodes_Avif() => Cells.Encodes(Library, "AVIF", Sources.Photo, exact: false, s => Encode(s, Format.Avif));

    private static byte[] Encode(RgbaImage source, Format format) =>
        VipsPixels.Encode(source, format) ?? throw new InvalidOperationException($"libvips does not write {format}.");
}
