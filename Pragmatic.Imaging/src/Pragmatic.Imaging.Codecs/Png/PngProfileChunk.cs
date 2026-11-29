using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>
///     An ICC profile as a PNG carries it: one <c>iCCP</c> chunk before the image data, a name, its terminator, the
///     compression method (0, zlib) and the profile deflated. The PNG specification allows an RGB profile on a colour
///     image and a grey one on a grey image, and nothing else.
/// </summary>
internal static class PngProfileChunk
{
    private static ReadOnlySpan<byte> Name => "ICC profile\0\0"u8;

    /// <exception cref="ArgumentException">The profile's colour space is not the image's.</exception>
    public static void Check(IccProfile profile, PngColorType colorType)
    {
        var expected = colorType is PngColorType.Gray or PngColorType.GrayAlpha ? "GRAY" : "RGB ";
        if (profile.ColorSpace != expected)
            throw new ArgumentException(
                $"A PNG of colour type {colorType} carries a '{expected.TrimEnd()}' profile; this one is '{profile.ColorSpace.TrimEnd()}'.",
                nameof(profile));
    }

    public static void Write(Stream output, IccProfile profile)
    {
        using var payload = new MemoryStream();
        payload.Write(Name);
        using (var zlib = new ZLibStream(payload, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(profile.Data);
        PngChunkWriter.Write(output, PngChunk.Iccp, payload.GetBuffer().AsSpan(0, (int)payload.Length));
    }
}
