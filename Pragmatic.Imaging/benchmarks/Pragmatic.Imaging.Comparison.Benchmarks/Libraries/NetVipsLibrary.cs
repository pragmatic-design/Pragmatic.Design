using NetVips;
using Pragmatic.Imaging.Benchmarks.Workload;
using VipsImage = NetVips.Image;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>
///     NetVips (libvips, JPEG through libjpeg-turbo): the thumbnail through <c>thumbnail_buffer</c>, its shrink-on-load
///     and Lanczos-3. libvips is lazy, so every stage ends in something that computes the pixels (a copy to memory or an
///     encode), or it would time the building of a graph. One thread, and its operation cache off, so a repeated call is
///     done again rather than answered from the cache.
/// </summary>
public sealed class NetVipsLibrary : IImagingLibrary
{
    // Built on first use, as in every library here: a memory measure of the other stages holds no raw photo.
    private VipsImage? _photo;
    private VipsImage? _small;

    public NetVipsLibrary()
    {
        NetVips.NetVips.Concurrency = 1;
        Cache.Max = 0;
        Cache.MaxFiles = 0;
        Cache.MaxMem = 0;
    }

    public string Name => "NetVips";

    public string Version =>
        $"{LibraryVersion.Of(typeof(VipsImage))} " +
        $"(libvips {NetVips.NetVips.Version(0)}.{NetVips.NetVips.Version(1)}.{NetVips.NetVips.Version(2)})";

    public int Decode(byte[] jpeg)
    {
        using var image = VipsImage.NewFromBuffer(jpeg);
        using var pixels = image.CopyMemory();
        return pixels.Width;
    }

    public int DecodeThumbnail(byte[] jpeg)
    {
        using var thumbnail = VipsImage.ThumbnailBuffer(jpeg, Fixtures.ThumbnailWidth, height: Fixtures.ThumbnailHeight);
        using var pixels = thumbnail.CopyMemory();
        return pixels.Width;
    }

    public byte[] DecodeThumbnailEncodeJpeg(byte[] jpeg)
    {
        using var thumbnail = VipsImage.ThumbnailBuffer(jpeg, Fixtures.ThumbnailWidth, height: Fixtures.ThumbnailHeight);
        return thumbnail.JpegsaveBuffer(q: Fixtures.JpegQuality);
    }

    public byte[] PngRoundTrip(byte[] png, bool fastest)
    {
        using var image = VipsImage.NewFromBuffer(png);
        return fastest ? image.PngsaveBuffer(compression: 1) : image.PngsaveBuffer();
    }

    public int ThumbnailFromRgba()
    {
        _photo ??= Load(Fixtures.Rgba4Mp, Fixtures.JpegWidth, Fixtures.JpegHeight);
        using var thumbnail = _photo.ThumbnailImage(Fixtures.ThumbnailWidth, height: Fixtures.ThumbnailHeight);
        using var pixels = thumbnail.CopyMemory();
        return pixels.Width;
    }

    public byte[] EncodeSmallJpeg() =>
        (_small ??= Load(Fixtures.RgbaSmall, Fixtures.SmallWidth, Fixtures.SmallHeight)).JpegsaveBuffer(q: Fixtures.JpegQuality);

    public void Dispose()
    {
        _photo?.Dispose();
        _small?.Dispose();
    }

    // The raw pixels as an image held in memory, computed once here, not in a timed stage.
    private static VipsImage Load(byte[] rgba, int width, int height)
    {
        using var view = VipsImage.NewFromMemory(rgba, width, height, 4, Enums.BandFormat.Uchar);
        return view.CopyMemory();
    }
}
