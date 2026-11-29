using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Comparison.Benchmarks.Libraries;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Comparison.Benchmarks;

/// <summary>
///     Before anything is timed, every library's every stage is run once and its output checked, and the run fails on
///     the first that is wrong: the sizes the stage names, a PNG round trip that gives back the source exactly, JPEGs an
///     independent decoder (SkiaSharp) reads at the right size. It also writes what time alone does not show: each
///     file's size, and the SSIM of the small encode against its source, which is the same for every library.
/// </summary>
public static class ComparisonVerification
{
    /// <summary>Checks every library, and returns the report of sizes and quality as markdown.</summary>
    public static string Run()
    {
        var pngSource = DecodeWithSkia(Fixtures.Png2Mp);
        var smallSource = new RgbaImage(Fixtures.SmallWidth, Fixtures.SmallHeight, Fixtures.RgbaSmall);
        var report = new StringBuilder();
        report.AppendLine("| Library | Version | Pipeline JPEG (B) | PNG zlib 1 (B) | PNG default (B) | Small JPEG q85 (B) | Small JPEG SSIM (luma) |");
        report.AppendLine("|---|---|---|---|---|---|---|");

        foreach (var name in ImagingLibraries.Names)
        {
            using var library = ImagingLibraries.Create(name);
            Check(library.Decode(Fixtures.Jpeg4Mp) == Fixtures.JpegWidth, $"{name}: the decode is not {Fixtures.JpegWidth} wide");
            Check(library.DecodeThumbnail(Fixtures.Jpeg4Mp) == Fixtures.SmallWidth, $"{name}: the thumbnail is not {Fixtures.SmallWidth} wide");
            Check(library.ThumbnailFromRgba() == Fixtures.SmallWidth, $"{name}: the thumbnail from RGBA is not {Fixtures.SmallWidth} wide");

            var pipeline = library.DecodeThumbnailEncodeJpeg(Fixtures.Jpeg4Mp);
            CheckSize(DecodeWithSkia(pipeline), Fixtures.SmallWidth, Fixtures.SmallHeight, $"{name}: the pipeline's JPEG");

            var pngFastest = library.PngRoundTrip(Fixtures.Png2Mp, fastest: true);
            var pngDefault = library.PngRoundTrip(Fixtures.Png2Mp, fastest: false);
            CheckSame(DecodeWithSkia(pngFastest), pngSource, $"{name}: the PNG round trip at zlib 1");
            CheckSame(DecodeWithSkia(pngDefault), pngSource, $"{name}: the PNG round trip at the default level");

            var small = library.EncodeSmallJpeg();
            var smallDecoded = DecodeWithSkia(small);
            CheckSize(smallDecoded, Fixtures.SmallWidth, Fixtures.SmallHeight, $"{name}: the small JPEG");
            var ssim = Ssim.Luma(smallDecoded, smallSource);

            report.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"| {name} | {library.Version} | {pipeline.Length:N0} | {pngFastest.Length:N0} | {pngDefault.Length:N0} | {small.Length:N0} | {ssim:F4} |"));
        }

        return report.ToString();
    }

    private static RgbaImage DecodeWithSkia(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("SkiaSharp cannot read the output.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidOperationException($"SkiaSharp decode: {result}.");
        var pixels = new byte[info.BytesSize];
        Marshal.Copy(bitmap.GetPixels(), pixels, 0, pixels.Length);
        return new RgbaImage(info.Width, info.Height, pixels);
    }

    private static void CheckSize(RgbaImage image, int width, int height, string what) =>
        Check(image.Width == width && image.Height == height, $"{what} is {image.Width} x {image.Height}, not {width} x {height}");

    private static void CheckSame(RgbaImage actual, RgbaImage expected, string what) =>
        Check(actual.Width == expected.Width && actual.Height == expected.Height && actual.Pixels.AsSpan().SequenceEqual(expected.Pixels),
            $"{what} does not give back the source's pixels");

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException($"Verification failed: {what}.");
    }
}
