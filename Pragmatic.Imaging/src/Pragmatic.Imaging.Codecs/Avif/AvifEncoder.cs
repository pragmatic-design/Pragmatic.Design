using Pragmatic.Imaging.Codecs.Av1;

namespace Pragmatic.Imaging.Codecs.Avif;

/// <summary>
///     Encodes RGBA to an AVIF still image: one AV1 key frame, 8-bit 4:2:0, intra-coded, in the AVIF container. Alpha is not
///     written; every pixel is taken as opaque.
/// </summary>
public static class AvifEncoder
{
    // The quantizer index from the quality: ravif's quality_to_quantizer, scaled so that 80 gives 99 where ravif gives 121.
    // This encoder searches fewer tools than rav1e at speed 4 (square blocks from 8×8 to 32×32 only), so at rav1e's
    // quantizer it loses detail rav1e keeps; at 99 it holds the native encoder's SSIM on the reference photographs
    // (TheAvifEncoderHoldsItsQualityTests), and keeps ravif's shape everywhere else.
    private const double QIndexScale = 99.0 / 121.0;

    /// <summary>The AVIF file of <paramref name="image" /> at <paramref name="quality" />, 0 to 100.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The quality is outside 0 to 100.</exception>
    public static byte[] Encode(PixelBuffer image, int quality) => Encode(image, quality, reconstructedLuma: null);

    /// <summary>
    ///     The file; when <paramref name="reconstructedLuma" /> is given, as long as the image's pixels, the luma a decoder
    ///     reconstructs from it, row after row.
    /// </summary>
    internal static byte[] Encode(PixelBuffer image, int quality, byte[]? reconstructedLuma)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(quality);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quality, 100);
        return EncodeAtQIndex(image, QIndex(quality), reconstructedLuma);
    }

    /// <summary>The file at the quantizer index <paramref name="qIndex" />, 1 to 255.</summary>
    internal static byte[] EncodeAtQIndex(PixelBuffer image, int qIndex, byte[]? reconstructedLuma) =>
        EncodeAtQIndex(image, qIndex, reconstructedLuma, null);

    /// <summary>
    ///     The file at <paramref name="qIndex" />; when <paramref name="reconstructedChroma" /> is given, the U plane then
    ///     the V plane a decoder reconstructs, each half the image's size rounded up, row after row.
    /// </summary>
    internal static byte[] EncodeAtQIndex(PixelBuffer image, int qIndex, byte[]? reconstructedLuma, byte[]? reconstructedChroma)
    {
        ArgumentNullException.ThrowIfNull(image);
        using var lease = new Rgba8Lease(image);
        image = lease.Image;

        var sequence = Av1Headers.SequenceHeader(image.Width, image.Height);
        Span<byte> prefix = stackalloc byte[Av1Headers.MostFramePrefix];
        var workspace = Av1EncoderWorkspace.Take();
        workspace.Source.Rent(image.Width, image.Height);
        workspace.Reconstruction.Rent(image.Width, image.Height);
        workspace.Source.FromRgba(image.Pixels);
        var encoder = workspace.Encoder;
        encoder.Encode(workspace.Source, workspace.Reconstruction, qIndex);
        var prefixLength = Av1Headers.WriteFramePrefix(
            encoder.Layout, encoder.Segmentation, encoder.FilterLevel, encoder.TileSizeBytes, encoder.TilesLength, prefix);
        var payload = workspace.Payload(sequence.Length + prefixLength + encoder.TilesLength);
        sequence.CopyTo(payload);
        prefix[..prefixLength].CopyTo(payload[sequence.Length..]);
        encoder.WriteTiles(payload[(sequence.Length + prefixLength)..]);
        if (reconstructedLuma is not null || reconstructedChroma is not null)
            encoder.Deblock();
        if (reconstructedLuma is not null)
            CopyLuma(workspace.Reconstruction, reconstructedLuma);
        if (reconstructedChroma is not null)
            CopyChroma(workspace.Reconstruction, reconstructedChroma);

        var configuration = new Av1Configuration(0, Av1Headers.Level, false, false, false, false, true, true, 0, null, sequence);
        var file = AvifContainerWriter.Write(payload, image.Width, image.Height, configuration, AvifColour.Srgb);
        Av1EncoderWorkspace.Give(workspace);
        return file;
    }

    private static int QIndex(int quality)
    {
        var q = quality / 100.0;
        var x = q >= 0.82 ? (1 - q) * 2.6 : q > 0.25 ? 0.875 - (0.5 * q) : 1 - q;
        return Math.Clamp((int)Math.Round(x * 255 * QIndexScale), 1, 255);
    }

    private static void CopyLuma(Av1Planes planes, Span<byte> destination)
    {
        for (var y = 0; y < planes.Height; y++)
            planes.Y.AsSpan(y * planes.LumaWidth, planes.Width).CopyTo(destination.Slice(y * planes.Width, planes.Width));
    }

    private static void CopyChroma(Av1Planes planes, Span<byte> destination)
    {
        var width = (planes.Width + 1) >> 1;
        var height = (planes.Height + 1) >> 1;
        for (var y = 0; y < height; y++)
        {
            planes.U.AsSpan(y * planes.ChromaWidth, width).CopyTo(destination.Slice(y * width, width));
            planes.V.AsSpan(y * planes.ChromaWidth, width).CopyTo(destination.Slice((width * height) + (y * width), width));
        }
    }
}
