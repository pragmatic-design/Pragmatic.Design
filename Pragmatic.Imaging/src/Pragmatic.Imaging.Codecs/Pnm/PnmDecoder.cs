using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Pnm;

/// <summary>
///     Decodes the Netpbm formats PBM, PGM and PPM, plain (P1 to P3) and binary (P4 to P6). A bitmap's 1 is black. A
///     maxval up to 255 gives 8-bit RGBA, each sample scaled to 0–255; a larger one keeps the depth, as
///     <see cref="PixelFormat.Gray16" /> or <see cref="PixelFormat.Rgb16" />, each sample scaled to 0–65,535. Every image
///     is opaque. PAM (P7) is not read.
/// </summary>
public static class PnmDecoder
{
    /// <summary>Whether the bytes start like a PBM, PGM or PPM file.</summary>
    public static bool IsPnm(ReadOnlySpan<byte> encoded) => PnmHeader.HasSignature(encoded);

    /// <summary>The size of the image, from its header.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not a PNM file this decoder reads.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded)
    {
        var header = PnmHeader.Read(encoded);
        return (header.Width, header.Height);
    }

    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a PNM file this decoder reads.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> encoded)
    {
        var header = PnmHeader.Read(encoded);
        // Checked before the buffer is allocated, so a header that names a huge image over a few bytes costs nothing.
        if (encoded.Length - header.DataOffset < Smallest(header))
            throw new ImageDecodeException("PNM: the samples are truncated.");
        var deep = header.MaxValue > 255;
        var format = !deep ? PixelFormat.Rgba8 : header.Channels == 3 ? PixelFormat.Rgb16 : PixelFormat.Gray16;
        var image = new PixelBuffer(header.Width, header.Height, format);
        try
        {
            if (header.Bitmap)
                Bitmap(encoded, header, image);
            else
                Samples(encoded, header, image);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // The fewest bytes the samples can take: exactly, for a binary file; a character a sample, for a plain one.
    private static long Smallest(in PnmHeader header)
    {
        long pixels = (long)header.Width * header.Height;
        if (header.Plain)
            return pixels * header.Channels;
        if (header.Bitmap)
            return (header.Width + 7L) / 8 * header.Height;
        return pixels * header.Channels * (header.MaxValue > 255 ? 2 : 1);
    }

    private static void Bitmap(ReadOnlySpan<byte> data, in PnmHeader header, PixelBuffer image)
    {
        var at = header.DataOffset;
        var rowBytes = (header.Width + 7) / 8;
        for (var y = 0; y < header.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < header.Width; x++)
            {
                bool black;
                if (header.Plain)
                {
                    // A plain bitmap's bits need no space between them.
                    PnmHeader.SkipSpaceAndComments(data, ref at);
                    if (at >= data.Length || data[at] is not ((byte)'0' or (byte)'1'))
                        throw new ImageDecodeException("PNM: the bitmap is truncated or holds something other than 0 and 1.");
                    black = data[at++] == (byte)'1';
                }
                else
                {
                    black = (data[at + y * rowBytes + x / 8] & (0x80 >> (x % 8))) != 0;
                }

                var value = black ? (byte)0 : (byte)255;
                row[x * 4] = value;
                row[x * 4 + 1] = value;
                row[x * 4 + 2] = value;
                row[x * 4 + 3] = 255;
            }
        }
    }

    private static void Samples(ReadOnlySpan<byte> data, in PnmHeader header, PixelBuffer image)
    {
        var channels = header.Channels;
        var max = header.MaxValue;
        var wide = max > 255;
        var target = wide ? 65535 : 255;
        var bytes = wide ? 2 : 1;
        var at = header.DataOffset;
        for (var y = 0; y < header.Height; y++)
        {
            var row = image.Row(y);
            for (var x = 0; x < header.Width; x++)
            {
                for (var c = 0; c < channels; c++)
                {
                    int sample;
                    if (header.Plain)
                    {
                        sample = PnmHeader.Number(data, ref at, "sample");
                    }
                    else
                    {
                        sample = wide ? BinaryPrimitives.ReadUInt16BigEndian(data[at..]) : data[at];
                        at += bytes;
                    }

                    if (sample > max)
                        throw new ImageDecodeException($"PNM: a sample of {sample} is above the maxval of {max}.");
                    // Rounded to the nearest: (sample × target + ⌊max / 2⌋) / max, in integers.
                    var scaled = (int)(((long)sample * target + max / 2) / max);
                    if (wide)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(row[((x * channels + c) * 2)..], (ushort)scaled);
                    }
                    else if (channels == 1)
                    {
                        row[x * 4] = (byte)scaled;
                        row[x * 4 + 1] = (byte)scaled;
                        row[x * 4 + 2] = (byte)scaled;
                    }
                    else
                    {
                        row[x * 4 + c] = (byte)scaled;
                    }
                }

                if (!wide)
                    row[x * 4 + 3] = 255;
            }
        }
    }
}
