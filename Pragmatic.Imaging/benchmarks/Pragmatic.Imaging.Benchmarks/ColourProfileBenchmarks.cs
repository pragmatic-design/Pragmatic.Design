using System.Buffers.Binary;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     What an embedded colour profile costs a load: the same 4 MP JPEG untagged (the sRGB-only path, the baseline), tagged
///     with Adobe RGB and converted to sRGB, and tagged and kept. Then the conversion alone, on 4 MP of RGBA.
/// </summary>
[MemoryDiagnoser]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByCategory)]
[CategoriesColumn]
public class ColourProfileBenchmarks
{
    private static readonly ImagingOptions Keep = new() { ColorProfile = ColorProfileHandling.Keep };

    private byte[] _untagged = null!;
    private byte[] _tagged = null!;
    private IccProfile _profile = null!;
    private PixelBuffer _rgba = null!;

    [GlobalSetup]
    public void Setup()
    {
        var profile = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Icc", "AdobeCompat-v4.icc"));
        _profile = IccProfile.Parse(profile);
        _untagged = Fixtures.Jpeg4Mp;
        _tagged = Tagged(_untagged, profile);
        _rgba = new PixelBuffer(Fixtures.JpegWidth, Fixtures.JpegHeight);
        Fixtures.Rgba4Mp.CopyTo(_rgba.Pixels);
    }

    [GlobalCleanup]
    public void Cleanup() => _rgba.Dispose();

    [Benchmark(Baseline = true), BenchmarkCategory("1 Load JPEG 4MP")]
    public uint Load_Untagged()
    {
        using var pipeline = ImagePipeline.Load(_untagged);
        return pipeline.Width;
    }

    [Benchmark, BenchmarkCategory("1 Load JPEG 4MP")]
    public uint Load_AdobeRgb_ToSrgb()
    {
        using var pipeline = ImagePipeline.Load(_tagged);
        return pipeline.Width;
    }

    [Benchmark, BenchmarkCategory("1 Load JPEG 4MP")]
    public uint Load_AdobeRgb_Kept()
    {
        using var pipeline = ImagePipeline.Load(_tagged, Keep);
        return pipeline.Width;
    }

    /// <summary>Converts the same buffer every time: each pass is the same table lookups over 4 MP.</summary>
    [Benchmark, BenchmarkCategory("2 Convert RGBA 4MP")]
    public bool Convert_AdobeRgb() => SrgbConversion.Convert(_rgba, _profile);

    /// <summary>The JPEG with the profile in one <c>APP2 ICC_PROFILE</c> segment after its start marker.</summary>
    private static byte[] Tagged(byte[] jpeg, byte[] profile)
    {
        var signature = "ICC_PROFILE\0"u8;
        var segment = new byte[4 + signature.Length + 2 + profile.Length];
        segment[0] = 0xFF;
        segment[1] = 0xE2;
        BinaryPrimitives.WriteUInt16BigEndian(segment.AsSpan(2), (ushort)(segment.Length - 2));
        signature.CopyTo(segment.AsSpan(4));
        segment[4 + signature.Length] = 1;
        segment[5 + signature.Length] = 1;
        profile.CopyTo(segment, 6 + signature.Length);
        return [.. jpeg.AsSpan(0, 2), .. segment, .. jpeg.AsSpan(2)];
    }
}
