using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     A server's upload path, in cumulative stages: decode a 4 MP JPEG; decode and thumbnail it into a
///     400 × 300 box; decode, thumbnail and encode the result as JPEG. And the PNG round trip: decode a
///     2 MP PNG and encode it again. Then two stages on their own: the resize from raw pixels, and the
///     JPEG encode of a thumbnail-sized image.
/// </summary>
/// <remarks>
///     Every category compares the managed codecs with the Rust library Pragmatic.Imaging shipped them
///     to replace, called directly (<see cref="NativePipeline" />), the baseline. Both engines run
///     single-threaded.
/// </remarks>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class UploadPathBenchmarks
{
    private byte[] _jpeg = null!;
    private byte[] _png = null!;
    private PixelBuffer _rgbaBuffer = null!;
    private PixelBuffer _smallBuffer = null!;

    [GlobalSetup]
    public void Setup()
    {
        _jpeg = Fixtures.Jpeg4Mp;
        _png = Fixtures.Png2Mp;
        _rgbaBuffer = new PixelBuffer(Fixtures.JpegWidth, Fixtures.JpegHeight);
        Fixtures.Rgba4Mp.CopyTo(_rgbaBuffer.Pixels);
        _smallBuffer = new PixelBuffer(Fixtures.SmallWidth, Fixtures.SmallHeight);
        Fixtures.RgbaSmall.CopyTo(_smallBuffer.Pixels);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _rgbaBuffer.Dispose();
        _smallBuffer.Dispose();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("1 Decode JPEG 4MP")]
    public int Decode_Native() => NativePipeline.Decode(_jpeg);

    [Benchmark, BenchmarkCategory("1 Decode JPEG 4MP")]
    public int Decode_Managed() => ManagedPipeline.Decode(_jpeg);

    [Benchmark(Baseline = true), BenchmarkCategory("2 Decode+Thumbnail")]
    public int Thumbnail_Native() => NativePipeline.DecodeThumbnail(_jpeg);

    [Benchmark, BenchmarkCategory("2 Decode+Thumbnail")]
    public int Thumbnail_Managed() => ManagedPipeline.DecodeThumbnail(_jpeg);

    /// <summary>The module as an application writes it before <c>LoadThumbnail</c>: the whole image decoded, then resized.</summary>
    [Benchmark, BenchmarkCategory("2 Decode+Thumbnail")]
    public uint Thumbnail_PipelineLoadThenThumbnail()
    {
        using var pipeline = ImagePipeline.Load(_jpeg).Thumbnail(Fixtures.ThumbnailWidth, Fixtures.ThumbnailHeight);
        return pipeline.Width;
    }

    /// <summary>The module's shrink-on-load: decoded at the DCT's reduction that covers the box, then resized.</summary>
    [Benchmark, BenchmarkCategory("2 Decode+Thumbnail")]
    public uint Thumbnail_PipelineLoadThumbnail()
    {
        using var pipeline = ImagePipeline.LoadThumbnail(_jpeg, Fixtures.ThumbnailWidth, Fixtures.ThumbnailHeight);
        return pipeline.Width;
    }

    [Benchmark(Baseline = true), BenchmarkCategory("3 Decode+Thumbnail+Encode JPEG")]
    public byte[] Pipeline_Native() => NativePipeline.DecodeThumbnailEncodeJpeg(_jpeg);

    [Benchmark, BenchmarkCategory("3 Decode+Thumbnail+Encode JPEG")]
    public byte[] Pipeline_Managed() => ManagedPipeline.DecodeThumbnailEncodeJpeg(_jpeg);

    [Benchmark(Baseline = true), BenchmarkCategory("4 PNG 2MP decode+encode")]
    public byte[] Png_Native() => NativePipeline.DecodeEncodePng(_png);

    [Benchmark, BenchmarkCategory("4 PNG 2MP decode+encode")]
    public byte[] Png_Managed() => ManagedPipeline.DecodeEncodePng(_png);

    // The native encoder writes a larger file: little compression. This row is the managed encoder at
    // its fastest zlib level, the comparison the time alone cannot make (verify prints the three sizes).
    [Benchmark, BenchmarkCategory("4 PNG 2MP decode+encode")]
    public byte[] Png_Managed_Fastest() => ManagedPipeline.DecodeEncodePng(_png, System.IO.Compression.CompressionLevel.Fastest);

    // What Pragmatic.Imaging writes, through the public call: zlib's level 2 (#1176), the row that must stay
    // faster than the native library's.
    [Benchmark, BenchmarkCategory("4 PNG 2MP decode+encode")]
    public byte[] Png_Pipeline()
    {
        using var pipeline = ImagePipeline.Load(_png);
        return pipeline.Encode(ImageFormat.Png);
    }

    [Benchmark(Baseline = true), BenchmarkCategory("5 Thumbnail from RGBA 4MP")]
    public unsafe int Resize_Native() => NativePipeline.ThumbnailFromRgba(_rgbaBuffer.Pointer, (nuint)_rgbaBuffer.ByteLength, Fixtures.JpegWidth, Fixtures.JpegHeight);

    [Benchmark, BenchmarkCategory("5 Thumbnail from RGBA 4MP")]
    public int Resize_Managed() => ManagedPipeline.ThumbnailFromRgba(_rgbaBuffer);

    [Benchmark(Baseline = true), BenchmarkCategory("6 Encode JPEG 400x267 q85")]
    public unsafe byte[] Encode_Native() => NativePipeline.EncodeJpeg(_smallBuffer.Pointer, (nuint)_smallBuffer.ByteLength, Fixtures.SmallWidth, Fixtures.SmallHeight);

    [Benchmark, BenchmarkCategory("6 Encode JPEG 400x267 q85")]
    public byte[] Encode_Managed() => ManagedPipeline.EncodeJpeg(_smallBuffer);

    /// <summary>The standard tables in one pass, as libjpeg-turbo's default does.</summary>
    [Benchmark, BenchmarkCategory("6 Encode JPEG 400x267 q85")]
    public byte[] Encode_Managed_StandardTables() => ManagedPipeline.EncodeJpeg(_smallBuffer, optimizeCoding: false);
}
