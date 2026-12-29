using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Codecs.Bmp;
using Pragmatic.Imaging.Codecs.Gif;
using Pragmatic.Imaging.Codecs.Ico;
using Pragmatic.Imaging.Codecs.Jpeg2000;
using Pragmatic.Imaging.Codecs.Pnm;
using Pragmatic.Imaging.Codecs.Qoi;
using Pragmatic.Imaging.Codecs.Svg;
using Pragmatic.Imaging.Codecs.Tga;
using Pragmatic.Imaging.Codecs.Tiff;
using Pragmatic.Imaging.Codecs.WebP;

namespace Pragmatic.Imaging.Engine;

/// <summary>
///     Which format encoded bytes are, from their signature: the formats the managed core reads, AVIF's container
///     among them. Anything else is <see cref="ImageFormat.Unknown" /> here, and <see cref="ImageDecoding" /> refuses it. Nothing past
///     the first bytes is read, and no extension is trusted. TGA has no signature: it is recognised last, by a header
///     whose every field holds a value the format defines.
/// </summary>
internal static class FormatSniffer
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    public static ImageFormat Detect(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith(PngSignature))
            return ImageFormat.Png;
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
            return ImageFormat.Jpeg;
        if (WebPDecoder.IsWebP(data))
            return ImageFormat.WebP;
        if (BmpDecoder.IsBmp(data))
            return ImageFormat.Bmp;
        if (GifDecoder.IsGif(data))
            return ImageFormat.Gif;
        if (TiffDecoder.IsTiff(data))
            return ImageFormat.Tiff;
        if (QoiDecoder.IsQoi(data))
            return ImageFormat.Qoi;
        if (PnmDecoder.IsPnm(data))
            return ImageFormat.Pnm;
        if (IcoDecoder.IsIco(data))
            return ImageFormat.Ico;
        if (SvgDecoder.IsSvg(data))
            return ImageFormat.Svg;
        if (AvifContainer.IsAvif(data))
            return ImageFormat.Avif;
        // A JP2 signature box, or a codestream's SOC followed by SIZ.
        if (Jpeg2000File.IsFile(data) || (data.Length >= 4 && data[0] == 0xFF && data[1] == 0x4F && data[2] == 0xFF && data[3] == 0x51))
            return ImageFormat.Jpeg2000;
        if (TgaDecoder.IsTga(data))
            return ImageFormat.Tga;
        return ImageFormat.Unknown;
    }
}
