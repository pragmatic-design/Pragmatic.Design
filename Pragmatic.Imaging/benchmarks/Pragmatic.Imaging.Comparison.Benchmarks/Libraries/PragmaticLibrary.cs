using System.IO.Compression;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>
///     Pragmatic.Imaging's managed core, through the same <see cref="ManagedPipeline" /> the regular benchmarks time:
///     the scaled JPEG decode and Lanczos-3 for the rest of the thumbnail.
/// </summary>
public sealed class PragmaticLibrary : IImagingLibrary
{
    // Built on first use, not with the library: Fixtures' inputs are encoded with SkiaSharp, and a memory measure of the
    // other stages must not load it.
    private PixelBuffer? _photo;
    private PixelBuffer? _small;

    public string Name => "Pragmatic.Imaging";

    public string Version => LibraryVersion.Of(typeof(PixelBuffer));

    public int Decode(byte[] jpeg) => ManagedPipeline.Decode(jpeg);

    public int DecodeThumbnail(byte[] jpeg) => ManagedPipeline.DecodeThumbnail(jpeg);

    public byte[] DecodeThumbnailEncodeJpeg(byte[] jpeg) => ManagedPipeline.DecodeThumbnailEncodeJpeg(jpeg);

    // The default is .NET's Optimal, zlib's level 6; the module itself writes at Fastest.
    public byte[] PngRoundTrip(byte[] png, bool fastest) =>
        ManagedPipeline.DecodeEncodePng(png, fastest ? CompressionLevel.Fastest : CompressionLevel.Optimal);

    public int ThumbnailFromRgba() =>
        ManagedPipeline.ThumbnailFromRgba(_photo ??= Buffer(Fixtures.Rgba4Mp, Fixtures.JpegWidth, Fixtures.JpegHeight));

    public byte[] EncodeSmallJpeg() =>
        ManagedPipeline.EncodeJpeg(_small ??= Buffer(Fixtures.RgbaSmall, Fixtures.SmallWidth, Fixtures.SmallHeight));

    public void Dispose()
    {
        _photo?.Dispose();
        _small?.Dispose();
    }

    private static PixelBuffer Buffer(byte[] rgba, int width, int height)
    {
        var buffer = new PixelBuffer(width, height);
        rgba.CopyTo(buffer.Pixels);
        return buffer;
    }
}
