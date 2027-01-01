using BenchmarkDotNet.Attributes;
using ImageMagick;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Comparison.Benchmarks;

/// <summary>
///     Decoding a 4 MP JPEG 2000 file: the managed decoder through <see cref="ImagePipeline.Load(byte[], ImagingOptions?)" />
///     against OpenJPEG through Magick.NET, on one thread each. The files are the workload's photo coded by OpenJPEG itself,
///     through Magick.NET: lossy (the 9/7 wavelet at quality 50) and lossless (the 5/3 wavelet). Before anything is timed
///     the two decodes are compared, and the setup throws when a sample differs by more than 1.
/// </summary>
/// <remarks>
///     Run each method alone, in both orders (<c>--filter "*Jpeg2000*Managed*"</c> then <c>"*Jpeg2000*OpenJpeg*"</c>, and
///     again the other way round), so a machine that drifts through the run does not favour the one measured first.
/// </remarks>
[MemoryDiagnoser]
public class Jpeg2000DecodeBenchmarks
{
    private byte[] _file = null!;

    [Params("lossy q50", "lossless")]
    public string Coding { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        ResourceLimits.Thread = 1;
        _file = Encode(Fixtures.Rgba4Mp, Coding);
        Verify();
    }

    /// <summary>The workload's photo, <paramref name="rgba" />, coded by OpenJPEG through Magick.NET as <paramref name="coding" /> names.</summary>
    internal static byte[] Encode(byte[] rgba, string coding)
    {
        using var photo = new MagickImage(rgba,
            new PixelReadSettings((uint)Fixtures.JpegWidth, (uint)Fixtures.JpegHeight, StorageType.Char, PixelMapping.RGBA));
        photo.HasAlpha = false;
        // ImageMagick's JPEG 2000 coder writes the reversible wavelet at quality 100 and a rate for the quality otherwise.
        photo.Quality = coding == "lossless" ? 100u : 50u;
        return photo.ToByteArray(MagickFormat.Jp2);
    }

    [Benchmark(Baseline = true)]
    public int Managed()
    {
        using var pipeline = ImagePipeline.Load(_file);
        return (int)pipeline.Width;
    }

    [Benchmark]
    public int OpenJpeg()
    {
        using var image = new MagickImage(_file);
        return (int)image.Width;
    }

    private void Verify()
    {
        using var pipeline = ImagePipeline.Load(_file);
        using var managed = PngDecoder.Decode(pipeline.Encode(ImageFormat.Png));
        using var reference = new MagickImage(_file);
        using var pixels = reference.GetPixels();
        var expected = pixels.ToByteArray(PixelMapping.RGBA) ?? throw new InvalidOperationException("Magick.NET returned no pixels.");
        var actual = managed.Pixels;
        if (managed.Width != (int)reference.Width || managed.Height != (int)reference.Height || actual.Length != expected.Length)
            throw new InvalidOperationException($"JPEG 2000 {Coding}: the managed decoder gives {managed.Width} x {managed.Height}, OpenJPEG {reference.Width} x {reference.Height}.");
        var worst = 0;
        for (var i = 0; i < expected.Length; i++)
            worst = Math.Max(worst, Math.Abs(actual[i] - expected[i]));
        if (worst > 1)
            throw new InvalidOperationException($"JPEG 2000 {Coding}: a sample differs from OpenJPEG's by {worst}.");
        Console.WriteLine($"JPEG 2000 {Coding}: {_file.Length} bytes, the managed decode within {worst} of OpenJPEG's.");
    }
}
