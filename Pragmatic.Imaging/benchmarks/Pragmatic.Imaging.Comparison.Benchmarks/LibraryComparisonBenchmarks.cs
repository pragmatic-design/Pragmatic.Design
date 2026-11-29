using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

namespace Pragmatic.Imaging.Comparison.Benchmarks;

/// <summary>
///     The stages of <c>UploadPathBenchmarks</c>, for every library an application would otherwise use: decode a 4 MP
///     JPEG; decode and thumbnail it into a 400 × 300 box; decode, thumbnail and encode it at quality 85; the 2 MP PNG
///     round trip at zlib level 1 and at each library's default; the thumbnail from raw pixels; the encode of a
///     thumbnail-sized photo. <see cref="ComparisonVerification" /> checks every library's output before anything is
///     timed.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class LibraryComparisonBenchmarks
{
    private IImagingLibrary _library = null!;
    private byte[] _jpeg = null!;
    private byte[] _png = null!;

    public static IEnumerable<string> Libraries => ImagingLibraries.Names;

    [ParamsSource(nameof(Libraries))]
    public string Library { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _jpeg = Fixtures.Jpeg4Mp;
        _png = Fixtures.Png2Mp;
        _library = ImagingLibraries.Create(Library);
    }

    [GlobalCleanup]
    public void Cleanup() => _library.Dispose();

    [Benchmark, BenchmarkCategory("1 Decode JPEG 4MP")]
    public int Decode() => _library.Decode(_jpeg);

    [Benchmark, BenchmarkCategory("2 Decode+Thumbnail")]
    public int Thumbnail() => _library.DecodeThumbnail(_jpeg);

    [Benchmark, BenchmarkCategory("3 Decode+Thumbnail+Encode JPEG")]
    public byte[] Pipeline() => _library.DecodeThumbnailEncodeJpeg(_jpeg);

    [Benchmark, BenchmarkCategory("4 PNG 2MP decode+encode, zlib 1")]
    public byte[] PngFastest() => _library.PngRoundTrip(_png, fastest: true);

    [Benchmark, BenchmarkCategory("4 PNG 2MP decode+encode, default level")]
    public byte[] PngDefault() => _library.PngRoundTrip(_png, fastest: false);

    [Benchmark, BenchmarkCategory("5 Thumbnail from RGBA 4MP")]
    public int Resize() => _library.ThumbnailFromRgba();

    [Benchmark, BenchmarkCategory("6 Encode JPEG 400x267 q85")]
    public byte[] Encode() => _library.EncodeSmallJpeg();
}
