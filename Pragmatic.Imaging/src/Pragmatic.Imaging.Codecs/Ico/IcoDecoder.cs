using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Ico;

/// <summary>
///     Decodes an icon (ICO) or a cursor (CUR) to the image a reader shows: its largest entry, the deepest of those that
///     tie. An entry is a PNG, decoded as one, or a bitmap with its AND mask (<see cref="IcoBitmap" />). A cursor's hotspot
///     is not read.
/// </summary>
public static class IcoDecoder
{
    private static ReadOnlySpan<byte> PngSignature => [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>Whether the bytes start like an icon or a cursor.</summary>
    public static bool IsIco(ReadOnlySpan<byte> encoded) => IcoEntry.HasSignature(encoded);

    /// <summary>The size of the largest image, as the directory gives it.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not an icon or a cursor.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded)
    {
        var entry = IcoEntry.Largest(encoded);
        return (entry.Width, entry.Height);
    }

    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or hold an entry this decoder does not read.</exception>
    public static PixelBuffer Decode(ReadOnlyMemory<byte> encoded)
    {
        var entry = IcoEntry.Largest(encoded.Span);
        if (entry.Offset < IcoEntry.HeaderSize || (long)entry.Offset + entry.Length > encoded.Length || entry.Length == 0)
            throw new ImageDecodeException("ICO: an entry's bytes lie outside the file.");
        var bytes = encoded.Slice(entry.Offset, entry.Length);
        return bytes.Span.StartsWith(PngSignature) ? PngDecoder.Decode(bytes) : IcoBitmap.Decode(bytes.Span);
    }
}
