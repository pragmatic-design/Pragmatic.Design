using System.Globalization;
using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Jpeg;
using Pragmatic.Imaging.Codecs.Png;
using Pragmatic.Imaging.Codecs.WebP;
using SkiaSharp;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     The bytes each encoder writes for the same pixels at the same nominal quality, the managed codecs against SkiaSharp with its
///     defaults: what an application that switches from one to the other stores and serves. A size is a property of the output,
///     not of a run, so it is computed once and printed rather than timed.
/// </summary>
/// <remarks>
///     The inputs: the synthetic photo of <see cref="Fixtures" /> (a gradient with edges and noise, generated, no provenance to
///     state), its thumbnail as the managed pipeline makes it from the 4 MP JPEG, and scikit-image's coffee (CC0, provenance in
///     the visual tests' <c>references.json</c>), a photograph. Each row gives both encoders the same pixels, so a gap is the
///     encoder and its defaults, never the decode or the resize in front of it.
/// </remarks>
public static class EncodedSizes
{
    public static void Run()
    {
        using var thumbnail = ManagedPipeline.Thumbnail(Fixtures.Jpeg4Mp);
        using var photo = Buffer(Fixtures.RgbaPhoto, Fixtures.PhotoWidth, Fixtures.PhotoHeight);
        using var image = Buffer(Fixtures.Rgba2Mp, Fixtures.PngWidth, Fixtures.PngHeight);
        using var small = Buffer(Fixtures.RgbaSmall, Fixtures.SmallWidth, Fixtures.SmallHeight);

        var rows = new List<Row>();
        foreach (var (name, pixels) in new[] { ("thumbnail 400x267", thumbnail), ("photograph 600x400", photo) })
        {
            rows.Add(new($"JPEG q{Fixtures.JpegQuality} {name}", Skia(pixels, SKEncodedImageFormat.Jpeg, Fixtures.JpegQuality),
                Jpeg(pixels, ChromaSubsampling.Auto)));
            rows.Add(new($"JPEG q{Fixtures.JpegQuality} {name}, managed at 4:2:0", Skia(pixels, SKEncodedImageFormat.Jpeg, Fixtures.JpegQuality),
                Jpeg(pixels, ChromaSubsampling.Half)));
        }

        foreach (var (name, pixels) in new[] { ("synthetic 1600x1200", image), ("photograph 600x400", photo) })
            rows.Add(new($"PNG {name}", Skia(pixels, SKEncodedImageFormat.Png, 100), PngEncoder.Encode(pixels).Length));

        foreach (var (name, pixels) in new[] { ("synthetic 1600x1200", image), ("photograph 600x400", photo), ("synthetic 400x267", small) })
            rows.Add(new($"WebP lossy q{WebPQuality} {name}", LibWebP.EncodeLossy(pixels, WebPQuality).Length,
                WebPEncoder.EncodeLossy(pixels, WebPQuality).Length));

        foreach (var (name, pixels) in new[] { ("synthetic 1600x1200", image), ("photograph 600x400", photo) })
        {
            var libwebp = LibWebP.EncodeLossless(pixels).Length;
            rows.Add(new($"WebP lossless {name}", libwebp, WebPEncoder.EncodeLossless(pixels).Length));
            rows.Add(new($"WebP lossless smallest {name}", libwebp,
                WebPEncoder.EncodeLossless(pixels, System.IO.Compression.CompressionLevel.SmallestSize).Length));
        }

        // What an application writes through ImagePipeline.Encode: each format at the module's own defaults, whatever the codec's are.
        var coffee = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "References", "Photographs", "coffee.png"));
        foreach (var (name, file, pixels) in new[] { ("synthetic 1600x1200", Fixtures.Png2Mp, image), ("photograph 600x400", coffee, photo) })
        {
            using var pipeline = ImagePipeline.Load(file);
            rows.Add(new($"Encode(Png) {name}", Skia(pixels, SKEncodedImageFormat.Png, 100), pipeline.Encode(ImageFormat.Png).Length));
            rows.Add(new($"Encode(Jpeg, 85) {name}", Skia(pixels, SKEncodedImageFormat.Jpeg, 85), pipeline.Encode(ImageFormat.Jpeg, 85).Length));
            rows.Add(new($"Encode(WebP, 75) {name}", LibWebP.EncodeLossy(pixels, WebPQuality).Length, pipeline.Encode(ImageFormat.WebP, 75).Length));
        }

        Console.WriteLine($"{"Encoded size",-52} {"SkiaSharp",12} {"Managed",12} {"Gap",8}");
        foreach (var row in rows)
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{row.Name,-52} {row.Reference,12:N0} {row.Managed,12:N0} {Math.Round((double)row.Managed / row.Reference - 1, 3),8:+0.0%;-0.0%;0.0%}"));
    }

    /// <summary>libwebp's default quality, the one the timing rows use.</summary>
    private const int WebPQuality = 75;

    private static PixelBuffer Buffer(byte[] rgba, int width, int height)
    {
        var buffer = new PixelBuffer(width, height);
        rgba.CopyTo(buffer.Pixels);
        return buffer;
    }

    private static int Jpeg(PixelBuffer pixels, ChromaSubsampling chroma)
    {
        using var output = new MemoryStream();
        JpegEncoder.Write(pixels, output, Fixtures.JpegQuality, chroma: chroma);
        return (int)output.Length;
    }

    /// <summary>SkiaSharp's encoder with its defaults for <paramref name="format" />: 4:2:0 for JPEG, every filter and zlib level 6 for PNG.</summary>
    private static unsafe int Skia(PixelBuffer pixels, SKEncodedImageFormat format, int quality)
    {
        var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var pixmap = new SKPixmap(info, (nint)pixels.Pointer, info.RowBytes);
        using var data = pixmap.Encode(format, quality) ?? throw new InvalidOperationException($"SkiaSharp did not encode {format}.");
        return (int)data.Size;
    }

    private sealed record Row(string Name, int Reference, int Managed);
}
