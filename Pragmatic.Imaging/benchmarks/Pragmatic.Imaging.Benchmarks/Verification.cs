using Pragmatic.Imaging.Benchmarks.Pipelines;
using Pragmatic.Imaging.Benchmarks.Workload;
using ImageMagick;
using Pragmatic.Imaging.Codecs;
using Pragmatic.Imaging.Codecs.Avif;
using SkiaSharp;

namespace Pragmatic.Imaging.Benchmarks;

/// <summary>
///     Checks, before anything is timed, that both engines compute what the benchmark names say: the
///     same geometry from the same input, and output an independent decoder reads back.
/// </summary>
public static class Verification
{
    public static void Run()
    {
        Check(NativePipeline.Decode(Fixtures.Jpeg4Mp) == Fixtures.JpegWidth, "native decode width");
        Check(ManagedPipeline.Decode(Fixtures.Jpeg4Mp) == Fixtures.JpegWidth, "managed decode width");

        var nativeThumb = NativePipeline.DecodeThumbnail(Fixtures.Jpeg4Mp);
        var managedThumb = ManagedPipeline.DecodeThumbnail(Fixtures.Jpeg4Mp);
        Check(nativeThumb == managedThumb, $"thumbnail widths differ: native {nativeThumb}, managed {managedThumb}");

        CheckDecodes(NativePipeline.DecodeThumbnailEncodeJpeg(Fixtures.Jpeg4Mp), managedThumb, "native pipeline");
        CheckDecodes(ManagedPipeline.DecodeThumbnailEncodeJpeg(Fixtures.Jpeg4Mp), managedThumb, "managed pipeline");
        var nativePng = NativePipeline.DecodeEncodePng(Fixtures.Png2Mp);
        CheckDecodes(nativePng, Fixtures.PngWidth, "native PNG round trip");
        CheckDecodes(ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp), Fixtures.PngWidth, "managed PNG round trip");

        using var rgba = new PixelBuffer(Fixtures.JpegWidth, Fixtures.JpegHeight);
        Fixtures.Rgba4Mp.CopyTo(rgba.Pixels);
        using var small = new PixelBuffer(Fixtures.SmallWidth, Fixtures.SmallHeight);
        Fixtures.RgbaSmall.CopyTo(small.Pixels);
        unsafe
        {
            var nativeResize = NativePipeline.ThumbnailFromRgba(rgba.Pointer, (nuint)rgba.ByteLength, Fixtures.JpegWidth, Fixtures.JpegHeight);
            Check(nativeResize == ManagedPipeline.ThumbnailFromRgba(rgba), "resize from RGBA: the widths differ");
            CheckDecodes(NativePipeline.EncodeJpeg(small.Pointer, (nuint)small.ByteLength, Fixtures.SmallWidth, Fixtures.SmallHeight), Fixtures.SmallWidth, "native JPEG encode");
        }

        CheckDecodes(ManagedPipeline.EncodeJpeg(small), Fixtures.SmallWidth, "managed JPEG encode");
        CheckAvifDecode();

        Check(NativePipeline.Decode(Fixtures.WebPLossy4Mp) == Fixtures.JpegWidth, "native WebP lossy decode width");
        Check(ManagedPipeline.DecodeWebP(Fixtures.WebPLossy4Mp) == Fixtures.JpegWidth, "managed WebP lossy decode width");
        Check(NativePipeline.Decode(Fixtures.WebPLossless2Mp) == Fixtures.PngWidth, "native WebP lossless decode width");
        Check(ManagedPipeline.DecodeWebP(Fixtures.WebPLossless2Mp) == Fixtures.PngWidth, "managed WebP lossless decode width");
        Check(Fixtures.WebPLossy4Mp.AsSpan(12, 4).SequenceEqual("VP8 "u8), "the lossy fixture is a VP8 file");
        Check(Fixtures.WebPLossless2Mp.AsSpan(12, 4).SequenceEqual("VP8L"u8), "the lossless fixture is a VP8L file");

        // What the PNG rows write, not only how fast: the deflate level trades one for the other.
        Console.WriteLine($"PNG 2MP round trip, bytes written: native {nativePng.Length:N0}, managed " +
            $"Optimal {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp).Length:N0}, " +
            $"Fastest {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp, System.IO.Compression.CompressionLevel.Fastest).Length:N0}, " +
            $"SmallestSize {ManagedPipeline.DecodeEncodePng(Fixtures.Png2Mp, System.IO.Compression.CompressionLevel.SmallestSize).Length:N0}.");
    }

    // The AVIF decode rows: both decoders read ravif's file of the 2 MP image to the same size.
    private static unsafe void CheckAvifDecode()
    {
        using var image = new PixelBuffer(Fixtures.PngWidth, Fixtures.PngHeight);
        Fixtures.Rgba2Mp.CopyTo(image.Pixels);
        var file = NativePipeline.EncodeAvif(image.Pointer, (nuint)image.ByteLength, Fixtures.PngWidth, Fixtures.PngHeight);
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
