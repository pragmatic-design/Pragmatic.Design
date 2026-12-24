using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using ImageMagick;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using SkiaSharp;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     Checks, before anything is timed, that the benchmarks compute what their names say: the expected
///     geometry from the input, and output an independent decoder reads back.
/// </summary>
public static class Verification
{
    public static void Run()
    {
        Check(ManagedPipeline.Decode(Fixtures.Jpeg4Mp) == Fixtures.JpegWidth, "managed decode width");

        var managedThumb = ManagedPipeline.DecodeThumbnail(Fixtures.Jpeg4Mp);
        Check(managedThumb == Fixtures.ThumbnailWidth, $"thumbnail width {managedThumb}, not {Fixtures.ThumbnailWidth}");

        CheckDecodes(ManagedPipeline.DecodeThumbnailEncodeJpeg(Fixtures.Jpeg4Mp), managedThumb, "managed pipeline");
        CheckDecodes(ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp), Fixtures.PngWidth, "managed PNG round trip");

        using var rgba = new PixelBuffer(Fixtures.JpegWidth, Fixtures.JpegHeight);
        Fixtures.Rgba4Mp.CopyTo(rgba.Pixels);
        using var small = new PixelBuffer(Fixtures.SmallWidth, Fixtures.SmallHeight);
        Fixtures.RgbaSmall.CopyTo(small.Pixels);
        Check(ManagedPipeline.ThumbnailFromRgba(rgba) == Fixtures.ThumbnailWidth, "resize from RGBA: the width differs");

        CheckDecodes(ManagedPipeline.EncodeJpeg(small), Fixtures.SmallWidth, "managed JPEG encode");
        CheckAvifDecode();

        Check(ManagedPipeline.DecodeWebP(Fixtures.WebPLossy4Mp) == Fixtures.JpegWidth, "managed WebP lossy decode width");
        Check(ManagedPipeline.DecodeWebP(Fixtures.WebPLossless2Mp) == Fixtures.PngWidth, "managed WebP lossless decode width");
        Check(Fixtures.WebPLossy4Mp.AsSpan(12, 4).SequenceEqual("VP8 "u8), "the lossy fixture is a VP8 file");
        Check(Fixtures.WebPLossless2Mp.AsSpan(12, 4).SequenceEqual("VP8L"u8), "the lossless fixture is a VP8L file");

        // What the PNG rows write, not only how fast: the deflate level trades one for the other.
        Console.WriteLine($"PNG 2MP round trip, bytes written: managed " +
            $"Optimal {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp).Length:N0}, " +
            $"Fastest {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp, System.IO.Compression.CompressionLevel.Fastest).Length:N0}, " +
            $"SmallestSize {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp, System.IO.Compression.CompressionLevel.SmallestSize).Length:N0}.");
    }

    // The AVIF decode rows: both decoders read ravif's file of the 2 MP image to the same size.
    private static void CheckAvifDecode()
    {
        var file = Fixtures.Avif2Mp;
        using var managed = AvifDecoder.Decode(file);
        using var magick = new MagickImage(file);
        Check(managed.Width == Fixtures.PngWidth && managed.Height == Fixtures.PngHeight, "managed AVIF decode size");
        Check(magick.Width == Fixtures.PngWidth && magick.Height == Fixtures.PngHeight, "ImageMagick AVIF decode size");
    }

    private static void CheckDecodes(byte[] encoded, int width, string what)
    {
        using var bitmap = SKBitmap.Decode(encoded);
        Check(bitmap is not null && bitmap.Width == width, $"{what}: SkiaSharp does not read back a {width}-pixel-wide image");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new InvalidOperationException($"Verification failed: {what}.");
    }
}
