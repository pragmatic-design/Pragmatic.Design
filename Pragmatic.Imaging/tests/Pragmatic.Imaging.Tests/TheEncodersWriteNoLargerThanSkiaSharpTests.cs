using System.Globalization;
using System.Text;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Testing.Assertions;
using SkiaSharp;

namespace Pragmatic.Imaging.Tests;

/// <summary>
///     The bytes this module writes for a photograph, against SkiaSharp's encoder given the same pixels at the same nominal quality:
///     what an application switching from one to the other stores and serves. The quality the files hold is the business of each
///     encoder's <c>HoldsItsQuality</c> tests; this holds the size.
/// </summary>
/// <remarks>
///     The photographs are scikit-image's sample data (provenance in <c>References/Photographs/references.json</c>). JPEG is held at
///     4:2:0, libjpeg's sampling: the default of quality 85 and up is 4:4:4, larger by choice (#1018, kept in #1176), since at the
///     same size its colour is closer to the source.
/// </remarks>
public sealed class TheEncodersWriteNoLargerThanSkiaSharpTests
{
    /// <summary>What an encoder may write beyond SkiaSharp's file before it counts as a gap.</summary>
    private const double Slack = 0.02;

    private static readonly string Photographs = Path.Combine(AppContext.BaseDirectory, "References", "Photographs");

    /// <summary>What <see cref="ImagePipeline.Encode" /> writes for PNG: zlib's level 2, which the module chose for this (#1176).</summary>
    [Fact]
    public void EncodeOfPng_OnEveryPhotograph_IsNoLarger() =>
        Hold("Encode(Png)", Slack, (file, _) => Pipeline(file, p => p.Encode(ImageFormat.Png)), pixels => Skia(pixels, SKEncodedImageFormat.Png, 100));

    [Fact]
    public void JpegAtLibjpegsSampling_OnEveryPhotograph_IsNoLarger() =>
        Hold("JPEG q85 4:2:0", Slack, (_, pixels) => Jpeg(pixels, ChromaSubsampling.Half), pixels => Skia(pixels, SKEncodedImageFormat.Jpeg, 85));

    /// <summary>What <see cref="ImagePipeline.Encode" /> writes for WebP at a quality: lossy, as SkiaSharp's same call (#1176).</summary>
    [Fact]
    public void EncodeOfWebP_OnEveryPhotograph_IsNoLarger() =>
        Hold("Encode(WebP, 75)", Slack, (file, _) => Pipeline(file, p => p.Encode(ImageFormat.WebP, 75)),
            pixels => LibWebP(pixels, SKWebpEncoderCompression.Lossy));

    /// <summary>
    ///     Lossless at the smallest size, the level held to libwebp's file at its default effort (#1194): it was 1.026 to 1.111 of it
    ///     before. The default level is held to the time of image-webp, the library it replaced, and to that library's file
    ///     (<c>TheWebPEncoderIsNoLargerThanTheNativeOneTests</c>).
    /// </summary>
    [Fact]
    public void WebPLosslessSmallest_OnEveryPhotograph_IsNoLarger() =>
        Hold("EncodeWebP(Lossless, SmallestSize)", Slack,
            (file, _) => Pipeline(file, p => p.EncodeWebP(WebPEncoding.Lossless, level: System.IO.Compression.CompressionLevel.SmallestSize)),
            pixels => LibWebP(pixels, SKWebpEncoderCompression.Lossless));

    /// <summary>The bytes <paramref name="encode" /> writes for the photograph loaded from <paramref name="file" />.</summary>
    private static int Pipeline(byte[] file, Func<ImagePipeline, byte[]> encode)
    {
        using var pipeline = ImagePipeline.Load(file);
        return encode(pipeline).Length;
    }

    /// <summary>
    ///     Each photograph's managed file, from its file or its pixels, at most <paramref name="slack" /> beyond SkiaSharp's from the
    ///     same pixels.
    /// </summary>
    private static void Hold(string what, double slack, Func<byte[], PixelBuffer, int> managed, Func<PixelBuffer, int> reference)
    {
        var table = new StringBuilder().AppendLine(CultureInfo.InvariantCulture, $"{what}: photograph | managed bytes | SkiaSharp bytes | managed / SkiaSharp");
        var failures = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Photographs, "*.png").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            using var pixels = Decode(File.ReadAllBytes(path));
            // The pixels SkiaSharp decoded, in a PNG with no profile: a load that kept rocket's iCCP would convert its colours before
            // writing, and the two encoders would no longer be given the same pixels.
            var file = Codecs.Png.PngEncoder.Encode(pixels, System.IO.Compression.CompressionLevel.Fastest);
            var ours = managed(file, pixels);
            var theirs = reference(pixels);
            var ratio = (double)ours / theirs;
            table.AppendLine(CultureInfo.InvariantCulture, $"  {name} | {ours} | {theirs} | {ratio:0.000}");
            if (ratio > 1 + slack)
                failures.Add($"{name}: {ratio:0.000} of SkiaSharp's file, over {1 + slack:0.00}");
        }

        failures.Should().BeEmpty(table.ToString());
    }

    private static int Jpeg(PixelBuffer pixels, ChromaSubsampling chroma)
    {
        using var output = new MemoryStream();
        JpegEncoder.Write(pixels, output, 85, chroma: chroma);
        return (int)output.Length;
    }

    /// <summary>SkiaSharp's encoder with its defaults: 4:2:0 for JPEG, every filter and zlib level 6 for PNG.</summary>
    private static unsafe int Skia(PixelBuffer pixels, SKEncodedImageFormat format, int quality)
    {
        var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var pixmap = new SKPixmap(info, (nint)pixels.Pointer, info.RowBytes);
        using var data = pixmap.Encode(format, quality) ?? throw new InvalidOperationException($"Skia cannot encode {format}.");
        return (int)data.Size;
    }

    private static unsafe int LibWebP(PixelBuffer pixels, SKWebpEncoderCompression compression)
    {
        var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var pixmap = new SKPixmap(info, (nint)pixels.Pointer, info.RowBytes);
        using var data = pixmap.Encode(new SKWebpEncoderOptions(compression, 75)) ?? throw new InvalidOperationException("Skia cannot encode WebP.");
        return (int)data.Size;
    }

    /// <summary>SkiaSharp's decoder, to unpremultiplied RGBA in a buffer both encoders read.</summary>
    private static unsafe PixelBuffer Decode(byte[] encoded)
    {
        using var data = SKData.CreateCopy(encoded);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("Skia cannot read the bytes.");
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidOperationException($"Skia decode: {result}.");

        var buffer = new PixelBuffer(info.Width, info.Height);
        new ReadOnlySpan<byte>((void*)bitmap.GetPixels(), info.BytesSize).CopyTo(buffer.Pixels);
        return buffer;
    }
}
