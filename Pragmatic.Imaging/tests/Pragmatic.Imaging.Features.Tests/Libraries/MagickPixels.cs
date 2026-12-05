using ImageMagick;
using ImageMagick.Formats;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests.Libraries;

/// <summary>Magick.NET (ImageMagick Q8): raw pixels in and out, and the files it writes as a reference.</summary>
public static class MagickPixels
{
    public const string Name = "Magick.NET";

    public static MagickImage From(RgbaImage image) =>
        new(image.Pixels, new PixelReadSettings((uint)image.Width, (uint)image.Height, StorageType.Char, PixelMapping.RGBA));

    public static RgbaImage To(MagickImage image)
    {
        using var copy = (MagickImage)image.Clone();
        copy.Depth = 8;
        return new RgbaImage((int)copy.Width, (int)copy.Height, copy.ToByteArray(MagickFormat.Rgba));
    }

    public static RgbaImage Decode(byte[] data)
    {
        using var image = new MagickImage(data);
        return To(image);
    }

    /// <summary>The file of that kind ImageMagick writes for the image, or null for a kind it does not write.</summary>
    public static byte[] Encode(RgbaImage source, Format format)
    {
        using var image = From(source);
        switch (format)
        {
            case Format.Jpeg:
                image.Quality = 90;
                return image.ToByteArray(MagickFormat.Jpeg);
            case Format.JpegProgressive:
                image.Quality = 90;
                image.Settings.Interlace = Interlace.Plane;
                return image.ToByteArray(MagickFormat.Pjpeg);
            case Format.Png:
                return image.ToByteArray(MagickFormat.Png32);
            case Format.Png16:
                return image.ToByteArray(MagickFormat.Png64);
            case Format.PngPalette:
                return image.ToByteArray(MagickFormat.Png8);
            case Format.PngGrey:
                image.Settings.SetDefines(new PngWriteDefines { BitDepth = 8 });
                image.ColorType = ColorType.Grayscale;
                return image.ToByteArray(MagickFormat.Png);
            case Format.WebPLossless:
                image.Settings.SetDefines(new WebPWriteDefines { Lossless = true });
                return image.ToByteArray(MagickFormat.WebP);
            case Format.WebPLossy:
                image.Quality = 90;
                return image.ToByteArray(MagickFormat.WebP);
            case Format.Gif:
                return image.ToByteArray(MagickFormat.Gif);
            case Format.Bmp:
                image.HasAlpha = false;
                return image.ToByteArray(MagickFormat.Bmp3);
            case Format.Tiff:
                return image.ToByteArray(MagickFormat.Tiff);
            case Format.Avif:
                image.Quality = 90;
                return image.ToByteArray(MagickFormat.Avif);
            default:
                throw new ArgumentOutOfRangeException(nameof(format), format, null);
        }
    }
}
