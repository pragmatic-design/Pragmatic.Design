using ImageMagick;
using ImageMagick.Formats;
using Pragmatic.Imaging.Benchmarks.Workload;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>
///     Magick.NET (ImageMagick, Q8): the thumbnail decodes with the <c>jpeg:size</c> hint, which lets libjpeg shrink on
///     load, then ImageMagick's Lanczos for the rest. One thread, through its resource limits.
/// </summary>
public sealed class MagickLibrary : IImagingLibrary
{
    // Built on first use, as in every library here: a memory measure of the other stages holds no raw photo.
    private MagickImage? _photo;
    private MagickImage? _small;

    public MagickLibrary() => ResourceLimits.Thread = 1;

    public string Name => "Magick.NET";

    public string Version =>
        // ImageMagickVersion reads "ImageMagick 7.1.2-36 Q8 x64 <commit>:<date> <url>": the name, version and depth.
        $"{LibraryVersion.Of(typeof(MagickImage))} ({string.Join(' ', MagickNET.ImageMagickVersion.Split(' ').Take(3))})";

    public int Decode(byte[] jpeg)
    {
        using var image = new MagickImage(jpeg);
        return (int)image.Width;
    }

    public int DecodeThumbnail(byte[] jpeg)
    {
        using var image = Thumbnail(jpeg);
        return (int)image.Width;
    }

    public byte[] DecodeThumbnailEncodeJpeg(byte[] jpeg)
    {
        using var image = Thumbnail(jpeg);
        image.Quality = Fixtures.JpegQuality;
        return image.ToByteArray(MagickFormat.Jpeg);
    }

    public byte[] PngRoundTrip(byte[] png, bool fastest)
    {
        using var image = new MagickImage(png);
        if (fastest)
            image.Settings.SetDefines(new PngWriteDefines { CompressionLevel = 1 });
        return image.ToByteArray(MagickFormat.Png);
    }

    public int ThumbnailFromRgba()
    {
        _photo ??= new MagickImage(Fixtures.Rgba4Mp, new PixelReadSettings((uint)Fixtures.JpegWidth, (uint)Fixtures.JpegHeight, StorageType.Char, PixelMapping.RGBA));
        using var thumbnail = (MagickImage)_photo.Clone();
        Resize(thumbnail);
        return (int)thumbnail.Width;
    }

    public byte[] EncodeSmallJpeg()
    {
        _small ??= new MagickImage(Fixtures.RgbaSmall, new PixelReadSettings((uint)Fixtures.SmallWidth, (uint)Fixtures.SmallHeight, StorageType.Char, PixelMapping.RGBA));
        using var image = (MagickImage)_small.Clone();
        image.Quality = Fixtures.JpegQuality;
        return image.ToByteArray(MagickFormat.Jpeg);
    }

    public void Dispose()
    {
        _photo?.Dispose();
        _small?.Dispose();
    }

    private static MagickImage Thumbnail(byte[] jpeg)
    {
        var settings = new MagickReadSettings
        {
            Defines = new JpegReadDefines { Size = new MagickGeometry((uint)Fixtures.ThumbnailWidth, (uint)Fixtures.ThumbnailHeight) },
        };
        var image = new MagickImage(jpeg, settings);
        Resize(image);
        return image;
    }

    private static void Resize(MagickImage image)
    {
        image.FilterType = FilterType.Lanczos;
        image.Resize(new MagickGeometry((uint)Fixtures.SmallWidth, (uint)Fixtures.SmallHeight) { IgnoreAspectRatio = true });
    }
}
