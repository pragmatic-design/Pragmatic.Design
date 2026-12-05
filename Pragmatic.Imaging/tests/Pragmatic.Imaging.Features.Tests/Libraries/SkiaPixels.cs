using System.Runtime.InteropServices;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Features.Tests.Libraries;

/// <summary>SkiaSharp: raw pixels in and out.</summary>
public static class SkiaPixels
{
    public const string Name = "SkiaSharp";

    public static SKBitmap From(RgbaImage image)
    {
        var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        Marshal.Copy(image.Pixels, 0, bitmap.GetPixels(), image.Pixels.Length);
        return bitmap;
    }

    public static RgbaImage To(SKBitmap bitmap)
    {
        var info = new SKImageInfo(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            using var pixmap = bitmap.PeekPixels();
            Expect.That(pixmap.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes), "SkiaSharp did not read its pixels back.");
        }
        finally
        {
            handle.Free();
        }

        return new RgbaImage(info.Width, info.Height, pixels);
    }

    /// <summary>
    ///     The image SkiaSharp decodes from the file, or null when it does not read that kind. Decoded straight to
    ///     unpremultiplied pixels: <c>SKBitmap.Decode</c> premultiplies, and reading that back loses a step of colour
    ///     under low alpha, which is the caller's choice, not the codec's.
    /// </summary>
    public static RgbaImage? Decode(byte[] data)
    {
        using var buffer = SKData.CreateCopy(data);
        using var codec = SKCodec.Create(buffer);
        if (codec is null)
            return null;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var result = codec.GetPixels(info, handle.AddrOfPinnedObject());
            Expect.That(result == SKCodecResult.Success, $"SkiaSharp's decode: {result}.");
        }
        finally
        {
            handle.Free();
        }

        return new RgbaImage(info.Width, info.Height, pixels);
    }

    /// <summary>The file SkiaSharp writes, or null when it does not write that kind.</summary>
    public static byte[]? Encode(SKBitmap bitmap, SKEncodedImageFormat format, int quality = 90)
    {
        using var data = bitmap.Encode(format, quality);
        return data?.ToArray();
    }
}
