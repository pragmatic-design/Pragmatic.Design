using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Metadata;

namespace Pragmatic.Imaging.Codecs.Color;

/// <summary>
///     The ICC profile a file carries: a JPEG's in its <c>APP2 ICC_PROFILE</c> segments, joined in their sequence
///     order, a PNG's in its <c>iCCP</c> chunk, inflated. A profile that is cut, out of sequence or not a profile is
///     ignored, and the file reads as sRGB, as browsers read it: a broken tag must not fail the decode of a good image.
/// </summary>
public static class EmbeddedProfiles
{
    /// <summary>An embedded profile larger than this is refused: no real profile comes near it.</summary>
    public const int MaximumSize = 16 * 1024 * 1024;

    private const byte App2 = 0xE2;
    private const uint Iccp = 0x69434350; // "iCCP"

    private static ReadOnlySpan<byte> IccSignature => "ICC_PROFILE\0"u8;

    /// <summary>The profile in a JPEG's APP2 segments, or null when it has none or it is broken.</summary>
    public static IccProfile? FromJpeg(ReadOnlySpan<byte> jpeg)
    {
        var segments = JpegSegments.Read(jpeg, out _);
        var parts = new SortedDictionary<int, byte[]>();
        var declared = 0;
        foreach (var segment in segments)
        {
            var payload = jpeg.Slice(segment.DataOffset, segment.DataLength);
            if (segment.Marker != App2 || payload.Length < IccSignature.Length + 2 || !payload.StartsWith(IccSignature))
                continue;
            int sequence = payload[IccSignature.Length];
            int count = payload[IccSignature.Length + 1];
            if (sequence == 0 || count == 0 || sequence > count || (declared != 0 && count != declared) || !parts.TryAdd(sequence, payload[(IccSignature.Length + 2)..].ToArray()))
                return null;
            declared = count;
        }

        if (parts.Count == 0 || parts.Count != declared)
            return null;
        var size = parts.Values.Sum(p => (long)p.Length);
        if (size > MaximumSize)
            return null;
        var profile = new byte[size];
        var at = 0;
        foreach (var part in parts.Values)
        {
            part.CopyTo(profile, at);
            at += part.Length;
        }

        return Parse(profile);
    }

    /// <summary>The profile in a PNG's iCCP chunk, or null when it has none or it is broken.</summary>
    public static IccProfile? FromPng(ReadOnlySpan<byte> png)
    {
        foreach (var chunk in PngChunks.Read(png, stopAtImageData: true))
        {
            if (chunk.Type != Iccp)
                continue;
            var data = png.Slice(chunk.DataOffset, chunk.DataLength);
            // A name of 1 to 79 bytes, its terminator, the compression method (0, zlib), then the stream.
            var end = data.IndexOf((byte)0);
            if (end is < 1 or > 79 || data.Length < end + 2 || data[end + 1] != 0)
                return null;
            return Inflate(data[(end + 2)..]) is { } profile ? Parse(profile) : null;
        }

        return null;
    }

    private static byte[]? Inflate(ReadOnlySpan<byte> compressed)
    {
        using var input = new MemoryStream(compressed.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[16 * 1024];
        try
        {
            int read;
            while ((read = zlib.Read(buffer)) > 0)
            {
                if (output.Length + read > MaximumSize)
                    return null;
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException)
        {
            // A corrupt stream: the profile is broken, the image is not.
            return null;
        }

        return output.ToArray();
    }

    private static IccProfile? Parse(byte[] profile)
    {
        try
        {
            return IccProfile.Parse(profile);
        }
        catch (ImageDecodeException)
        {
            // Not a profile, or a tag it needs is malformed: the image reads as sRGB, as it did before.
            return null;
        }
    }
}
