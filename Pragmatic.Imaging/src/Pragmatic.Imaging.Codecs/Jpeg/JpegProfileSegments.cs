using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     An ICC profile as a JPEG carries it (ICC.1, annex B.4): <c>APP2</c> segments, each <c>ICC_PROFILE\0</c>, its
///     sequence number from 1 and the count, then up to 65,519 bytes of the profile, so a profile fits in 255 segments.
/// </summary>
internal static class JpegProfileSegments
{
    /// <summary>A segment's length field counts itself (2), the signature (12) and the two numbers (2).</summary>
    private const int ChunkSize = ushort.MaxValue - 2 - 14;

    private const int MaximumSegments = 255;

    private static ReadOnlySpan<byte> Signature => "ICC_PROFILE\0"u8;

    /// <exception cref="ArgumentException">The profile is not RGB, which the three YCbCr components this encoder writes need, or is too large.</exception>
    public static void Check(IccProfile profile)
    {
        if (profile.ColorSpace != "RGB ")
            throw new ArgumentException($"A JPEG of colour components carries an RGB profile; this one is '{profile.ColorSpace.TrimEnd()}'.", nameof(profile));
        if (profile.Data.Length > (long)ChunkSize * MaximumSegments)
            throw new ArgumentException($"A JPEG carries a profile of at most {ChunkSize * MaximumSegments} bytes; this one is {profile.Data.Length}.", nameof(profile));
    }

    public static void Write(Stream output, IccProfile profile)
    {
        var data = profile.Data;
        var count = (data.Length + ChunkSize - 1) / ChunkSize;
        Span<byte> head = stackalloc byte[4 + 14];
        head[0] = 0xFF;
        head[1] = JpegMarker.App2;
        Signature.CopyTo(head[4..]);
        head[17] = (byte)count;
        for (var i = 0; i < count; i++)
        {
            var chunk = data.AsSpan(i * ChunkSize, Math.Min(ChunkSize, data.Length - i * ChunkSize));
            BinaryPrimitives.WriteUInt16BigEndian(head[2..], (ushort)(2 + 14 + chunk.Length));
            head[16] = (byte)(i + 1);
            output.Write(head);
            output.Write(chunk);
        }
    }
}
