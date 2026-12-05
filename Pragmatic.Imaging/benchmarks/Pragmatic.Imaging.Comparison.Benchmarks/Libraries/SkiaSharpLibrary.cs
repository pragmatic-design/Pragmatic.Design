using System.Runtime.InteropServices;
using Pragmatic.Imaging.Benchmarks.Workload;
using SkiaSharp;

namespace Pragmatic.Imaging.Comparison.Benchmarks.Libraries;

/// <summary>
///     SkiaSharp (Skia, JPEG through libjpeg-turbo): the thumbnail decodes at the smallest scale the codec offers that
///     still covers the box, then Skia's Mitchell cubic for the rest. Skia has no Lanczos filter.
/// </summary>
public sealed class SkiaSharpLibrary : IImagingLibrary
{
    private static readonly SKSamplingOptions Cubic = new(SKCubicResampler.Mitchell);

    // Built on first use, as in every library here: a memory measure of the other stages holds no raw photo.
    private SKBitmap? _photo;
    private SKBitmap? _small;

    public string Name => "SkiaSharp";

    public string Version => LibraryVersion.Of(typeof(SKBitmap));

    public int Decode(byte[] jpeg)
    {
        using var bitmap = SKBitmap.Decode(jpeg) ?? throw new InvalidOperationException("SkiaSharp did not decode the JPEG.");
        return bitmap.Width;
    }

    public int DecodeThumbnail(byte[] jpeg)
    {
        using var thumbnail = Thumbnail(jpeg);
        return thumbnail.Width;
    }

    public byte[] DecodeThumbnailEncodeJpeg(byte[] jpeg)
    {
        using var thumbnail = Thumbnail(jpeg);
        using var data = thumbnail.Encode(SKEncodedImageFormat.Jpeg, Fixtures.JpegQuality);
        return data.ToArray();
    }

    public byte[] PngRoundTrip(byte[] png, bool fastest)
    {
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidOperationException("SkiaSharp did not decode the PNG.");
        using var pixmap = bitmap.PeekPixels();
        using var data = pixmap.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.AllFilters, fastest ? 1 : 6))
            ?? throw new InvalidOperationException("SkiaSharp did not encode the PNG.");
        return data.ToArray();
    }

    public int ThumbnailFromRgba()
    {
        _photo ??= Bitmap(Fixtures.Rgba4Mp, Fixtures.JpegWidth, Fixtures.JpegHeight);
        using var thumbnail = _photo.Resize(new SKImageInfo(Fixtures.SmallWidth, Fixtures.SmallHeight, SKColorType.Rgba8888, SKAlphaType.Opaque), Cubic);
        return thumbnail.Width;
    }

    public byte[] EncodeSmallJpeg()
    {
        _small ??= Bitmap(Fixtures.RgbaSmall, Fixtures.SmallWidth, Fixtures.SmallHeight);
        using var data = _small.Encode(SKEncodedImageFormat.Jpeg, Fixtures.JpegQuality);
        return data.ToArray();
    }

    public void Dispose()
    {
        _photo?.Dispose();
        _small?.Dispose();
    }

    private static SKBitmap Thumbnail(byte[] jpeg)
    {
        using var data = SKData.CreateCopy(jpeg);
        using var codec = SKCodec.Create(data) ?? throw new InvalidOperationException("SkiaSharp did not open the JPEG.");
        var size = codec.Info.Size;
        foreach (var scale in new[] { 0.125f, 0.25f, 0.5f })
        {
            var scaled = codec.GetScaledDimensions(scale);
            if (scaled.Width >= Fixtures.SmallWidth && scaled.Height >= Fixtures.SmallHeight)
            {
                size = scaled;
                break;
            }
        }

        var info = new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
        using var decoded = new SKBitmap(info);
        var result = codec.GetPixels(info, decoded.GetPixels());
        if (result != SKCodecResult.Success)
            throw new InvalidOperationException($"SkiaSharp scaled decode: {result}.");
        return decoded.Resize(new SKImageInfo(Fixtures.SmallWidth, Fixtures.SmallHeight, SKColorType.Rgba8888, SKAlphaType.Opaque), Cubic)
            ?? throw new InvalidOperationException("SkiaSharp did not resize the thumbnail.");
    }

    private static SKBitmap Bitmap(byte[] rgba, int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque));
        Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
        return bitmap;
    }
}
