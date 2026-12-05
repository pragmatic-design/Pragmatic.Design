using NetVips;
using Pragmatic.Testing.Visual;
using VipsImage = NetVips.Image;

namespace Pragmatic.Imaging.Features.Tests.Libraries;

/// <summary>NetVips (libvips): raw pixels in and out, and the files it writes as a reference.</summary>
public static class VipsPixels
{
    public const string Name = "NetVips";

    public static VipsImage From(RgbaImage image)
    {
        using var view = VipsImage.NewFromMemory(image.Pixels, image.Width, image.Height, 4, Enums.BandFormat.Uchar);
        return view.Copy(interpretation: Enums.Interpretation.Srgb).CopyMemory();
    }

    /// <summary>Any image libvips holds, as 8-bit sRGB with alpha: a 16-bit one shifted down, a grey one spread.</summary>
    public static RgbaImage To(VipsImage image)
    {
        var current = image;
        var owned = new List<VipsImage>();
        try
        {
            if (current.Format != Enums.BandFormat.Uchar)
                owned.Add(current = current.Cast(Enums.BandFormat.Uchar, shift: true));
            if (current.Bands < 3)
                owned.Add(current = current.Colourspace(Enums.Interpretation.Srgb));
            if (current.Bands == 3)
                owned.Add(current = current.Bandjoin(255));
            var pixels = current.WriteToMemory<byte>();
            return new RgbaImage(current.Width, current.Height, pixels);
        }
        finally
        {
            foreach (var step in owned)
                step.Dispose();
        }
    }

    public static RgbaImage Decode(byte[] data)
    {
        using var image = VipsImage.NewFromBuffer(data);
        return To(image);
    }

    /// <summary>The file of that kind libvips writes for the image, or null for a kind it does not write (BMP).</summary>
    public static byte[]? Encode(RgbaImage source, Format format)
    {
        using var image = From(source);
        using var rgb = image.ExtractBand(0, n: 3);
        switch (format)
        {
            case Format.Jpeg:
                return rgb.JpegsaveBuffer(q: 90);
            case Format.JpegProgressive:
                return rgb.JpegsaveBuffer(q: 90, interlace: true);
            case Format.Png:
                return image.PngsaveBuffer();
            case Format.Png16:
            {
                using var wide = image.Cast(Enums.BandFormat.Ushort);
                using var scaled = wide * 257;
                using var cast = scaled.Cast(Enums.BandFormat.Ushort);
                using var rgb16 = cast.Copy(interpretation: Enums.Interpretation.Rgb16);
                return rgb16.PngsaveBuffer(bitdepth: 16);
            }
            case Format.PngPalette:
                return rgb.PngsaveBuffer(palette: true, dither: 0);
            case Format.PngGrey:
            {
                using var grey = image.ExtractBand(0);
                using var bw = grey.Copy(interpretation: Enums.Interpretation.Bw);
                return bw.PngsaveBuffer();
            }
            case Format.WebPLossless:
                return image.WebpsaveBuffer(lossless: true);
            case Format.WebPLossy:
                return image.WebpsaveBuffer(q: 90);
            case Format.Gif:
                return rgb.GifsaveBuffer(dither: 0);
            case Format.Bmp:
                return null;
            case Format.Tiff:
                return image.TiffsaveBuffer();
            case Format.Avif:
                return rgb.HeifsaveBuffer(q: 90, compression: Enums.ForeignHeifCompression.Av1);
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
    }
}
