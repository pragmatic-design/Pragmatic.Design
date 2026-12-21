using System.Globalization;
using System.Text;
using ImageMagick;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using Pragmatic.Imaging.Engine;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using Xunit.Abstractions;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The managed AVIF encoder measured on photographs against their source, through an independent decoder
///     (ImageMagick with libheif): SSIM of luma and PSNR beside the native encoder (ravif), which has one setting, 80.
/// </summary>
/// <remarks>
///     At 80 the managed encoder holds the native one's SSIM less <see cref="SameSettingSlack" />. At the other settings
///     there is no native file to compare with, so the file and the SSIM must rise with the quality, and each setting holds
///     a floor. The table a failure carries has every size.
/// </remarks>
public sealed class TheAvifEncoderHoldsItsQualityTests(ITestOutputHelper output)
{
    private const double SameSettingSlack = 0.002;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    [NativeRequiredFact]
    public void Every_photograph_holds_the_native_quality_at_80_and_rises_with_the_setting()
    {
        var table = new StringBuilder().AppendLine(
            "photograph | managed 50: SSIM, PSNR, bytes | managed 80 | managed 95 | native 80 | managed / native bytes at 80");
        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Photographs, "*.png").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            using var source = Load(path);
            var reference = Pixels(source);
            var low = Measure(AvifEncoder.Encode(source, 50), reference);
            var middle = Measure(AvifEncoder.Encode(source, 80), reference);
            var high = Measure(AvifEncoder.Encode(source, 95), reference);
            using var nativeFile = NativeCodec.Encode(source, ImageFormat.Avif, 80);
            var native = Measure(nativeFile.AsSpan().ToArray(), reference);
            table.AppendLine(CultureInfo.InvariantCulture,
                $"  {name} | {low} | {middle} | {high} | {native} | {(double)middle.Bytes / native.Bytes:0.000}");

            if (middle.Ssim < native.Ssim - SameSettingSlack)
                failures.Add($"{name}: SSIM {middle.Ssim:0.0000} at 80, more than {SameSettingSlack} under the native {native.Ssim:0.0000}");
            if (!(low.Bytes < middle.Bytes && middle.Bytes < high.Bytes))
                failures.Add($"{name}: the file does not grow with the quality");
            if (!(low.Ssim < middle.Ssim && middle.Ssim < high.Ssim))
                failures.Add($"{name}: the SSIM does not rise with the quality");
            if (low.Ssim < 0.92 || middle.Ssim < 0.96 || high.Ssim < 0.985)
                failures.Add($"{name}: an SSIM under its floor (0.92 at 50, 0.96 at 80, 0.985 at 95)");
        }

        output.WriteLine(table.ToString());
        failures.Should().BeEmpty(table.ToString());
    }

    private static Result Measure(byte[] file, RgbaImage source)
    {
        using var magick = new MagickImage(file);
        magick.Depth = 8;
        var decoded = new RgbaImage((int)magick.Width, (int)magick.Height, magick.ToByteArray(MagickFormat.Rgba));
        return new Result(Ssim.Luma(decoded, source), Psnr.Rgb(decoded, source), file.Length);
    }

    private static PixelBuffer Load(string path)
    {
        using var magick = new MagickImage(path);
        magick.Depth = 8;
        var buffer = new PixelBuffer((int)magick.Width, (int)magick.Height);
        magick.ToByteArray(MagickFormat.Rgba).CopyTo(buffer.Pixels);
        return buffer;
    }

    private static RgbaImage Pixels(PixelBuffer image) => new(image.Width, image.Height, image.Pixels.ToArray());

    private sealed record Result(double Ssim, double Psnr, int Bytes)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Ssim:0.0000}, {Psnr:0.00}, {Bytes}");
    }
}
