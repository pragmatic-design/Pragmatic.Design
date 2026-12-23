using Pragmatic.Imaging;

namespace Pragmatic.Imaging.Samples.Samples;

/// <summary>
///     Encoding to the AVIF and TIFF formats, each loaded back. TIFF is lossless; AVIF is lossy at the quality it is
///     written at, so the round trip gives the same size and close, not equal, pixels.
/// </summary>
public static class AvifTiffEncodeSample
{
    public static void Run(string outputDir)
    {
        Console.WriteLine("--- AVIF + TIFF encoding ---");

        var source = ImagePipeline
            .Load(QrCode.GeneratePng("avif-tiff-demo", moduleSize: 6))
            .Resize(256, 256)
            .Encode(ImageFormat.Png);

        // TIFF: lossless, flexible. Encode then probe the result to prove it round-trips.
        var tiff = ImagePipeline.Load(source).Encode(ImageFormat.Tiff);
        File.WriteAllBytes(Path.Combine(outputDir, "encode.tiff"), tiff);
        var tiffInfo = ImageInfo.FromBytes(tiff);
        Console.WriteLine($"  encode.tiff           {tiff.Length} bytes (re-probe: {tiffInfo.Width}x{tiffInfo.Height} {tiffInfo.Format})");

        // AVIF: AV1-based, high compression. quality maps to the AV1 quantizer; lower quality = smaller file.
        var avif = ImagePipeline.Load(source).Encode(ImageFormat.Avif, quality: 60);
        File.WriteAllBytes(Path.Combine(outputDir, "encode.avif"), avif);
        using var decoded = ImagePipeline.Load(avif);
        Console.WriteLine($"  encode.avif           {avif.Length} bytes (AVIF quality 60, decoded back: {decoded.Width}x{decoded.Height})");

        Console.WriteLine();
    }
}
