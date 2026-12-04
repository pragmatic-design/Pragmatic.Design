using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Animations;
using Pragmatic.Imaging.Codecs.Transforms;

namespace Pragmatic.Imaging.Codecs.WebP;

public static partial class WebPEncoder
{
    private const int MaxDuration = (1 << 24) - 1;

    /// <summary>
    ///     Writes every frame of the animation as an animated WebP, each frame lossless (VP8L) over the whole canvas, not
    ///     blended and not disposed, so that each shows as it is held. A duration is written to the millisecond, at most
    ///     16,777.215 seconds; the play count as it is held, WebP's loop count.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The canvas is wider or taller than 16,384 pixels, or the play count above 65,535.</exception>
    public static byte[] EncodeAnimation(Animation animation)
    {
        using var output = new MemoryStream();
        WriteAnimation(animation, output);
        return output.ToArray();
    }

    /// <inheritdoc cref="EncodeAnimation" />
    public static void WriteAnimation(Animation animation, Stream output)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(animation.PlayCount, ushort.MaxValue, nameof(animation));

        var frames = new Vp8LBitWriter[animation.Frames.Count];
        try
        {
            var opaque = true;
            for (var n = 0; n < frames.Length; n++)
            {
                frames[n] = Encode(animation.Frames[n].Image);
                opaque &= PixelRows.IsOpaque(animation.Frames[n].Image);
            }

            // RIFF, VP8X, ANIM, then one ANMF per frame, each a 16-byte header and its VP8L chunk.
            long body = 4 + ChunkHeaderSize + ExtendedChunkSize + ChunkHeaderSize + 6;
            foreach (var frame in frames)
                body += ChunkHeaderSize + 16 + ChunkHeaderSize + Padded(frame.Written.Length);
            if (body > uint.MaxValue - 8)
                throw new ArgumentOutOfRangeException(nameof(animation), "The animation is larger than a RIFF file holds.");

            Span<byte> head = stackalloc byte[12 + ChunkHeaderSize + ExtendedChunkSize + ChunkHeaderSize + 6];
            "RIFF"u8.CopyTo(head);
            BinaryPrimitives.WriteUInt32LittleEndian(head[4..], (uint)body);
            "WEBPVP8X"u8.CopyTo(head[8..]);
            BinaryPrimitives.WriteUInt32LittleEndian(head[16..], ExtendedChunkSize);
            head[20] = (byte)(0x02 | (opaque ? 0 : 0x10));
            WriteUInt24(head[24..], animation.Width - 1);
            WriteUInt24(head[27..], animation.Height - 1);
            "ANIM"u8.CopyTo(head[30..]);
            BinaryPrimitives.WriteUInt32LittleEndian(head[34..], 6);
            BinaryPrimitives.WriteUInt16LittleEndian(head[42..], (ushort)animation.PlayCount);
            output.Write(head);

            Span<byte> frameHead = stackalloc byte[ChunkHeaderSize + 16 + ChunkHeaderSize];
            for (var n = 0; n < frames.Length; n++)
            {
                var payload = frames[n].Written;
                frameHead.Clear();
                "ANMF"u8.CopyTo(frameHead);
                BinaryPrimitives.WriteUInt32LittleEndian(frameHead[4..], (uint)(16 + ChunkHeaderSize + Padded(payload.Length)));
                WriteUInt24(frameHead[14..], animation.Width - 1);
                WriteUInt24(frameHead[17..], animation.Height - 1);
                var milliseconds = Math.Round(animation.Frames[n].Delay.TotalMilliseconds, MidpointRounding.AwayFromZero);
                WriteUInt24(frameHead[20..], (int)Math.Min(milliseconds, MaxDuration));
                // Not blended (bit 1), not disposed (bit 0).
                frameHead[23] = 0x02;
                "VP8L"u8.CopyTo(frameHead[24..]);
                BinaryPrimitives.WriteUInt32LittleEndian(frameHead[28..], (uint)payload.Length);
                output.Write(frameHead);
                output.Write(payload);
                if ((payload.Length & 1) == 1)
                    output.WriteByte(0);
            }
        }
        finally
        {
            foreach (var frame in frames)
                frame?.Dispose();
        }
    }
}
