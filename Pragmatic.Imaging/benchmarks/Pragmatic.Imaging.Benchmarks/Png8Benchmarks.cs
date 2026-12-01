using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     An indexed PNG of the 600 x 400 photo, quantized to 256 colours, plain and dithered: the same palette work as the GIF
///     encoder's, then deflate in place of LZW. The native library wrote no PNG8, so there is no baseline beside it.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class Png8Benchmarks
{
    private PixelBuffer _photo = null!;

    [GlobalSetup]
    public void Setup()
    {
        _photo = new PixelBuffer(Fixtures.PhotoWidth, Fixtures.PhotoHeight);
        Fixtures.RgbaPhoto.CopyTo(_photo.Pixels);
    }

    [GlobalCleanup]
    public void Cleanup() => _photo.Dispose();

    [Benchmark, BenchmarkCategory("Encode PNG8 photo 600x400")]
    public byte[] EncodePng8Photo_Managed() => Png8Encoder.Encode(_photo);

    [Benchmark, BenchmarkCategory("Encode PNG8 photo 600x400, dithered")]
    public byte[] EncodePng8PhotoDithered_Managed() => Png8Encoder.Encode(_photo, dither: true);
}
