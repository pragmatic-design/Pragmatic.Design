using Pragmatic.Imaging.Features.Tests.Libraries;

namespace Pragmatic.Imaging.Features.Tests;

[FeatureLibrary("Magick.NET")]
public class MagickNetCodecs
{
    private const string Library = MagickPixels.Name;

    [Fact, Feature("Decode", "JPEG, baseline")]
    public void Magick_Decodes_JpegBaseline() => Cells.Decodes(Library, Format.Jpeg, Sources.Photo, exact: false, MagickPixels.Decode);

    [Fact, Feature("Decode", "JPEG, progressive")]
    public void Magick_Decodes_JpegProgressive() => Cells.Decodes(Library, Format.JpegProgressive, Sources.Photo, exact: false, MagickPixels.Decode);

    [Fact, Feature("Decode", "PNG, 8-bit RGBA")]
    public void Magick_Decodes_PngRgba() => Cells.Decodes(Library, Format.Png, Sources.Translucent, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "PNG, 16-bit")]
    public void Magick_Decodes_Png16() => Cells.Decodes(Library, Format.Png16, Sources.Translucent, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "PNG, indexed")]
    public void Magick_Decodes_PngIndexed() => Cells.Decodes(Library, Format.PngPalette, Sources.Paletted, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "PNG, grey")]
    public void Magick_Decodes_PngGrey() => Cells.Decodes(Library, Format.PngGrey, Sources.Grey, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "WebP, lossless")]
    public void Magick_Decodes_WebPLossless() => Cells.Decodes(Library, Format.WebPLossless, Sources.Translucent, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "WebP, lossy")]
    public void Magick_Decodes_WebPLossy() => Cells.Decodes(Library, Format.WebPLossy, Sources.Photo, exact: false, MagickPixels.Decode);

    [Fact, Feature("Decode", "GIF")]
    public void Magick_Decodes_Gif() => Cells.Decodes(Library, Format.Gif, Sources.Paletted, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "BMP")]
    public void Magick_Decodes_Bmp() => Cells.Decodes(Library, Format.Bmp, Sources.Photo, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "TIFF")]
    public void Magick_Decodes_Tiff() => Cells.Decodes(Library, Format.Tiff, Sources.Photo, exact: true, MagickPixels.Decode);

    [Fact, Feature("Decode", "AVIF")]
    public void Magick_Decodes_Avif() => Cells.Decodes(Library, Format.Avif, Sources.Photo, exact: false, MagickPixels.Decode);

    [Fact, Feature("Encode", "JPEG")]
    public void Magick_Encodes_Jpeg() => Cells.Encodes(Library, "JPEG", Sources.Photo, exact: false, s => MagickPixels.Encode(s, Format.Jpeg));

    [Fact, Feature("Encode", "PNG")]
    public void Magick_Encodes_Png() => Cells.Encodes(Library, "PNG", Sources.Translucent, exact: true, s => MagickPixels.Encode(s, Format.Png));

    [Fact, Feature("Encode", "WebP, lossless")]
    public void Magick_Encodes_WebPLossless() => Cells.Encodes(Library, "WebP lossless", Sources.Translucent, exact: true, s => MagickPixels.Encode(s, Format.WebPLossless));

    [Fact, Feature("Encode", "WebP, lossy")]
    public void Magick_Encodes_WebPLossy() => Cells.Encodes(Library, "WebP lossy", Sources.Photo, exact: false, s => MagickPixels.Encode(s, Format.WebPLossy));

    [Fact, Feature("Encode", "GIF")]
    public void Magick_Encodes_Gif() => Cells.Encodes(Library, "GIF", Sources.Paletted, exact: true, s => MagickPixels.Encode(s, Format.Gif));

    [Fact, Feature("Encode", "BMP")]
    public void Magick_Encodes_Bmp() => Cells.Encodes(Library, "BMP", Sources.Photo, exact: true, s => MagickPixels.Encode(s, Format.Bmp));

    [Fact, Feature("Encode", "TIFF")]
    public void Magick_Encodes_Tiff() => Cells.Encodes(Library, "TIFF", Sources.Photo, exact: true, s => MagickPixels.Encode(s, Format.Tiff));

    [Fact, Feature("Encode", "AVIF")]
    public void Magick_Encodes_Avif() => Cells.Encodes(Library, "AVIF", Sources.Photo, exact: false, s => MagickPixels.Encode(s, Format.Avif));
}
