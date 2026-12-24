namespace Pragmatic.Imaging.Tests.Parity;

/// <summary>
///     The native library's answers, recorded call by call before it was removed (<see cref="FrozenNativeStore" />):
///     the reference the managed codecs and operations are held to. Each method names the call it answers; there is
///     no library behind it any more, so an input no recording names fails the test instead of being answered.
/// </summary>
internal static class NativeReference
{
    internal readonly record struct Image(byte[] Rgba, int Width, int Height);

    /// <summary>A file the native library wrote: its size, and the SHA-256 of its bytes.</summary>
    internal readonly record struct Encoded(int Length, string Sha256);

    /// <summary>The pixels the native library read: their size, and the SHA-256 of the RGBA bytes.</summary>
    internal readonly record struct Decoded(int Width, int Height, string Sha256);

    /// <summary>A file the native library wrote, decoded by SkiaSharp and measured against its source.</summary>
    internal readonly record struct Measured(int Length, double Ssim, double Psnr, double DeltaE);

    /// <summary>The SHA-256 of managed bytes, to compare with a recorded one.</summary>
    public static string Digest(ReadOnlySpan<byte> bytes) => FrozenNativeStore.Digest(bytes);

    /// <summary>One of the pipeline's pixel operations, by the name the parity test gives it. The pixels are kept.</summary>
    public static Image Apply(Image source, string operation)
    {
        var recording = Recorded("apply", $"{source.Width}x{source.Height} {operation}", source.Rgba);
        return new Image(recording.Bytes!, recording.Width, recording.Height);
    }

    /// <summary>The side, in modules, of the native QR code (the qrcode crate, level M): what the managed one replaced.</summary>
    public static int QrSide(string text) => Recorded("qr", text, []).Width;

    /// <summary>The native WebP encoder, lossless whatever the quality: what the managed one replaced.</summary>
    public static Encoded EncodeWebP(Image source) => Encode(source, ImageFormat.WebP, 90);

    /// <summary>The native BMP encoder: what the managed one replaced.</summary>
    public static Encoded EncodeBmp(Image source) => Encode(source, ImageFormat.Bmp, 90);

    /// <summary>The native GIF encoder: what the managed one replaced.</summary>
    public static Encoded EncodeGif(Image source) => Encode(source, ImageFormat.Gif, 90);

    /// <summary>The native TIFF encoder: what the managed one replaced.</summary>
    public static Encoded EncodeTiff(Image source) => Encode(source, ImageFormat.Tiff, 90);

    /// <summary>The native AVIF encoder (ravif, whose one setting is 80): its file, kept, to read and to measure.</summary>
    public static byte[] EncodeAvif(Image source) => Recorded("encode-avif", $"{source.Width}x{source.Height} 80", source.Rgba).Bytes!;

    /// <summary>The native JPEG encoder at a quality setting, measured: what the managed one replaced.</summary>
    public static Measured MeasureJpeg(Image source, byte quality) => Measure(source, ImageFormat.Jpeg, quality);

    /// <summary>The native GIF encoder, measured: what the managed one replaced.</summary>
    public static Measured MeasureGif(Image source) => Measure(source, ImageFormat.Gif, 90);

    /// <summary>The native decoder: what the managed one replaced, on the same file. Throws where it refused the file.</summary>
    public static Decoded Decode(byte[] encoded)
    {
        var recording = Refusing(Recorded("decode", "", encoded));
        return new Decoded(recording.Width, recording.Height, recording.Sha256);
    }

    /// <summary>As <see cref="Decode" />, with the pixels kept, for a comparison within a tolerance.</summary>
    public static Image DecodePixels(byte[] encoded)
    {
        var recording = Refusing(Recorded("decode-pixels", "", encoded));
        return new Image(recording.Bytes!, recording.Width, recording.Height);
    }

    private static FrozenNativeStore.Recording Refusing(FrozenNativeStore.Recording recording) => recording.Refused
        ? throw new ImagingException("The native library refused this file.", ImagingError.DecodeFailed)
        : recording;

    private static Encoded Encode(Image source, ImageFormat format, byte quality)
    {
        var recording = Recorded("encode", $"{source.Width}x{source.Height} {format} {quality}", source.Rgba);
        return new Encoded(recording.Length, recording.Sha256);
    }

    private static Measured Measure(Image source, ImageFormat format, byte quality)
    {
        var recording = Recorded("measure", $"{source.Width}x{source.Height} {format} {quality}", source.Rgba);
        return new Measured(recording.Length, recording.Ssim!.Value, recording.Psnr!.Value, recording.DeltaE!.Value);
    }

    private static FrozenNativeStore.Recording Recorded(string operation, string arguments, ReadOnlySpan<byte> input) =>
        FrozenNativeStore.Read(FrozenNativeStore.Key(operation, arguments, input));
}
