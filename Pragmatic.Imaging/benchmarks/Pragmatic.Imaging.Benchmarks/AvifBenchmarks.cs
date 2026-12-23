using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using ImageMagick;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     AVIF encode: the managed AV1 encoder against ravif, through the native library, at the quality where the managed
///     encoder holds ravif's SSIM. The 2 MP image, a photograph and the thumbnail-sized photo, from pixels already in memory.
///     AVIF decode: the managed decoder against ImageMagick, each from ravif's file of the 2 MP image and of the photograph
///     to RGBA in memory.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class AvifBenchmarks
{
    private const int Quality = 80;

    private PixelBuffer _image = null!;
    private PixelBuffer _photo = null!;
    private PixelBuffer _small = null!;
    private byte[] _encodedImage = null!;
    private byte[] _encodedPhoto = null!;

    [GlobalSetup]
    public unsafe void Setup()
    {
        _image = new PixelBuffer(Fixtures.PngWidth, Fixtures.PngHeight);
        Fixtures.Rgba2Mp.CopyTo(_image.Pixels);
        _photo = new PixelBuffer(Fixtures.PhotoWidth, Fixtures.PhotoHeight);
        Fixtures.RgbaPhoto.CopyTo(_photo.Pixels);
        _small = new PixelBuffer(Fixtures.SmallWidth, Fixtures.SmallHeight);
        Fixtures.RgbaSmall.CopyTo(_small.Pixels);
        // The files the decode rows read are ravif's, so the managed decoder never reads its own encoder's choices. The
        // 2 MP one is committed, being the one ravif writes differently on each host (Fixtures.Avif2Mp).
        _encodedImage = Fixtures.Avif2Mp;
        _encodedPhoto = NativePipeline.EncodeAvif(_photo.Pointer, (nuint)_photo.ByteLength, Fixtures.PhotoWidth, Fixtures.PhotoHeight);
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _image.Dispose();
        _photo.Dispose();
        _small.Dispose();
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Encode AVIF 2MP")]
    public unsafe byte[] EncodeAvif_Native() => NativePipeline.EncodeAvif(_image.Pointer, (nuint)_image.ByteLength, Fixtures.PngWidth, Fixtures.PngHeight);

    [Benchmark, BenchmarkCategory("Encode AVIF 2MP")]
    public byte[] EncodeAvif_Managed() => AvifEncoder.Encode(_image, Quality);

    [Benchmark(Baseline = true), BenchmarkCategory("Encode AVIF photo 600x400")]
    public unsafe byte[] EncodeAvifPhoto_Native() => NativePipeline.EncodeAvif(_photo.Pointer, (nuint)_photo.ByteLength, Fixtures.PhotoWidth, Fixtures.PhotoHeight);

    [Benchmark, BenchmarkCategory("Encode AVIF photo 600x400")]
    public byte[] EncodeAvifPhoto_Managed() => AvifEncoder.Encode(_photo, Quality);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode AVIF 2MP")]
    public byte[] DecodeAvif_Magick() => DecodeWithMagick(_encodedImage);

    [Benchmark, BenchmarkCategory("Decode AVIF 2MP")]
    public int DecodeAvif_Managed() => DecodeManaged(_encodedImage);

    [Benchmark(Baseline = true), BenchmarkCategory("Decode AVIF photo 600x400")]
    public byte[] DecodeAvifPhoto_Magick() => DecodeWithMagick(_encodedPhoto);

    [Benchmark, BenchmarkCategory("Decode AVIF photo 600x400")]
    public int DecodeAvifPhoto_Managed() => DecodeManaged(_encodedPhoto);

    // Both decoders end at 8-bit RGBA in memory: ImageMagick's pixels exported as RGBA, the managed buffer as it is.
    private static byte[] DecodeWithMagick(byte[] file)
    {
        using var image = new MagickImage(file);
        return image.ToByteArray(MagickFormat.Rgba);
    }

    private static int DecodeManaged(byte[] file)
    {
        using var image = AvifDecoder.Decode(file);
        return image.Pixels[^1];
    }

    [Benchmark(Baseline = true), BenchmarkCategory("Encode AVIF 400x267")]
    public unsafe byte[] EncodeAvifSmall_Native() => NativePipeline.EncodeAvif(_small.Pointer, (nuint)_small.ByteLength, Fixtures.SmallWidth, Fixtures.SmallHeight);

    [Benchmark, BenchmarkCategory("Encode AVIF 400x267")]
    public byte[] EncodeAvifSmall_Managed() => AvifEncoder.Encode(_small, Quality);
}
