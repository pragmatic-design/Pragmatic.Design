using Pragmatic.Imaging.Features.Tests.Libraries;
using Pragmatic.Testing.Visual;

namespace Pragmatic.Imaging.Features.Tests;

/// <summary>
///     The oracle's other library: it writes the file a decode cell reads, and reads the file an encode cell writes, and is
///     never the library under test. ImageMagick by default; libvips when ImageMagick is under test, with SkiaSharp to read
///     a BMP and Pragmatic.Imaging to write one, which libvips does neither of.
/// </summary>
public static class Reference
{
    /// <summary>A file of that kind, written by another library than <paramref name="underTest" />, checked to be that kind.</summary>
    public static byte[] Encode(RgbaImage source, Format format, string underTest)
    {
        var file = underTest == MagickPixels.Name ? VipsPixels.Encode(source, format) ?? PragmaticBmp(source) : MagickPixels.Encode(source, format);
        CheckKind(file, format);
        return file;
    }

    /// <summary>The pixels of a file, read by another library than <paramref name="underTest" />.</summary>
    public static RgbaImage Decode(byte[] file, string underTest)
    {
        if (underTest != MagickPixels.Name)
            return MagickPixels.Decode(file);
        if (file.Length > 2 && file[0] == (byte)'B' && file[1] == (byte)'M')
            return SkiaPixels.Decode(file) ?? throw new InvalidOperationException("SkiaSharp did not read the BMP.");
        return VipsPixels.Decode(file);
    }

    private static byte[] PragmaticBmp(RgbaImage source)
    {
        using var pipeline = ImagePipeline.Load(VipsPixels.Encode(source, Format.Png)!);
        return pipeline.Encode(ImageFormat.Bmp);
    }

    // The reference file is the kind the row names, or the cell would prove another one.
    private static void CheckKind(byte[] file, Format format)
    {
        switch (format)
        {
            case Format.Png:
                Expect.That(PngHeader(file) is (8, 6), $"The reference PNG is {PngHeader(file)}, not 8-bit RGBA.");
                break;
            case Format.Png16:
                Expect.That(PngHeader(file).Depth == 16, $"The reference PNG is {PngHeader(file)}, not 16-bit.");
                break;
            case Format.PngPalette:
                Expect.That(PngHeader(file).ColourType == 3, $"The reference PNG is {PngHeader(file)}, not indexed.");
                break;
            case Format.PngGrey:
                Expect.That(PngHeader(file) is (8, 0), $"The reference PNG is {PngHeader(file)}, not 8-bit grey.");
                break;
            case Format.Jpeg:
                Expect.That(HasJpegFrame(file, 0xC0) || HasJpegFrame(file, 0xC1), "The reference JPEG is not baseline.");
                break;
            case Format.JpegProgressive:
                Expect.That(HasJpegFrame(file, 0xC2), "The reference JPEG is not progressive.");
                break;
            case Format.WebPLossless:
                Expect.That(WebPChunk(file, "VP8L"), "The reference WebP is not lossless.");
                break;
            case Format.WebPLossy:
                Expect.That(WebPChunk(file, "VP8 "), "The reference WebP is not lossy.");
                break;
        }
    }

    // IHDR: bit depth at byte 24, colour type at byte 25.
    private static (int Depth, int ColourType) PngHeader(byte[] file) => (file[24], file[25]);

    private static bool HasJpegFrame(byte[] file, byte marker)
    {
        for (var i = 2; i + 3 < file.Length;)
        {
            if (file[i] != 0xFF)
                return false;
            var kind = file[i + 1];
            if (kind == marker)
                return true;
            if (kind is 0xDA or 0xD9)
                return false;
            i += 2 + (file[i + 2] << 8 | file[i + 3]);
        }

        return false;
    }

    private static bool WebPChunk(byte[] file, string fourCc)
    {
        var text = System.Text.Encoding.ASCII.GetString(file, 0, Math.Min(file.Length, 64));
        return text.Contains(fourCc, StringComparison.Ordinal);
    }
}
