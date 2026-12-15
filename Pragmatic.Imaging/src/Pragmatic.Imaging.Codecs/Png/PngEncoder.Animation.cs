using System.Buffers.Binary;
using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Animations;

namespace Pragmatic.Imaging.Codecs.Png;

public static partial class PngEncoder
{
    /// <summary>
    ///     Writes every frame of the animation as an APNG: 8-bit RGB when every frame is opaque, RGBA otherwise; each frame
    ///     over the whole canvas, replacing it (<c>SOURCE</c>) and kept (<c>NONE</c>), so that each shows as it is held; the
    ///     first frame is the default image as well. A delay is written to the millisecond, or in hundredths of a second
    ///     above 65.535 seconds, at most 655.35 seconds; the play count as it is held.
    /// </summary>
    public static byte[] EncodeAnimation(Animation animation, CompressionLevel level = CompressionLevel.Optimal)
    {
        using var output = new MemoryStream();
        WriteAnimation(animation, output, level);
        return output.ToArray();
    }

    /// <inheritdoc cref="EncodeAnimation" />
    public static void WriteAnimation(Animation animation, Stream output, CompressionLevel level = CompressionLevel.Optimal)
    {
        ArgumentNullException.ThrowIfNull(animation);
        ArgumentNullException.ThrowIfNull(output);

        var deflate = Deflate(level);
        var leases = new PixelBuffer[animation.Frames.Count];
        try
        {
            var opaque = true;
            for (var n = 0; n < leases.Length; n++)
            {
                leases[n] = PixelConversion.ToRgba8(animation.Frames[n].Image);
                opaque &= IsOpaque(leases[n].Pixels);
            }

            var layout = new PngRowLayout(opaque ? PngColorType.Rgb : PngColorType.Rgba, 8, opaque ? 3 : 4);
            output.Write(Signature);
            WriteHeader(output, animation.Width, animation.Height, layout.ColorType, layout.BitDepth);
            Span<byte> control = stackalloc byte[8];
            BinaryPrimitives.WriteInt32BigEndian(control, leases.Length);
            BinaryPrimitives.WriteInt32BigEndian(control[4..], animation.PlayCount);
            PngChunkWriter.Write(output, PngChunk.Actl, control);

            var sequence = 0;
            for (var n = 0; n < leases.Length; n++)
            {
                WriteFrameControl(output, sequence++, animation.Width, animation.Height, animation.Frames[n].Delay);
                if (n == 0)
                {
                    using var idat = new PngIdatWriter(output);
                    WriteRows(leases[n], idat, layout, opaque, deflate);
                    idat.Finish();
                    continue;
                }

                using var fdat = PngIdatWriter.FrameData(output, sequence);
                WriteRows(leases[n], fdat, layout, opaque, deflate);
                fdat.Finish();
                sequence = fdat.Sequence;
            }

            PngChunkWriter.Write(output, PngChunk.Iend, ReadOnlySpan<byte>.Empty);
        }
        finally
        {
            for (var n = 0; n < leases.Length; n++)
            {
                if (leases[n] is { } lease && !ReferenceEquals(lease, animation.Frames[n].Image))
                    lease.Dispose();
            }
        }
    }

    private static void WriteFrameControl(Stream output, int sequence, int width, int height, TimeSpan delay)
    {
        // Milliseconds while they fit the numerator; hundredths of a second beyond, the coarsest denominator a reader
        // need not special-case.
        var milliseconds = (long)Math.Round(delay.TotalMilliseconds, MidpointRounding.AwayFromZero);
        var (numerator, denominator) = milliseconds <= ushort.MaxValue
            ? ((int)milliseconds, 1000)
            : ((int)Math.Min((milliseconds + 5) / 10, ushort.MaxValue), 100);

        Span<byte> fctl = stackalloc byte[26];
        BinaryPrimitives.WriteInt32BigEndian(fctl, sequence);
        BinaryPrimitives.WriteInt32BigEndian(fctl[4..], width);
        BinaryPrimitives.WriteInt32BigEndian(fctl[8..], height);
        BinaryPrimitives.WriteInt32BigEndian(fctl[12..], 0);
        BinaryPrimitives.WriteInt32BigEndian(fctl[16..], 0);
        BinaryPrimitives.WriteUInt16BigEndian(fctl[20..], (ushort)numerator);
        BinaryPrimitives.WriteUInt16BigEndian(fctl[22..], (ushort)denominator);
        fctl[24] = ApngFrameControl.DisposeNone;
        fctl[25] = ApngFrameControl.BlendSource;
        PngChunkWriter.Write(output, PngChunk.Fctl, fctl);
    }
}
