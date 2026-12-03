using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Qoi;

/// <summary>
///     Decodes the Quite OK Image format (the specification of 2021, version 1.0) to RGBA. A file of three channels is
///     opaque. The colour space byte is read and not acted on: sRGB and linear samples are returned as they are stored.
/// </summary>
public static class QoiDecoder
{
    // The specification's own bound, so that a header cannot ask for more than a reference decoder would allocate.
    private const long MaxPixels = 400_000_000;

    /// <summary>Whether the bytes start like a QOI file.</summary>
    public static bool IsQoi(ReadOnlySpan<byte> encoded) =>
        encoded.Length >= 4 && encoded[0] == (byte)'q' && encoded[1] == (byte)'o' && encoded[2] == (byte)'i' && encoded[3] == (byte)'f';

    /// <summary>The size of the image, from its header.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not a QOI file this decoder reads.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded) => Header(encoded);

    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a QOI file.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> encoded)
    {
        var (width, height) = Header(encoded);
        var image = new PixelBuffer(width, height);
        try
        {
            Pixels(encoded[QoiFormat.HeaderSize..], image.Pixels);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static (int Width, int Height) Header(ReadOnlySpan<byte> encoded)
    {
        if (!IsQoi(encoded))
            throw new ImageDecodeException("QOI: the file does not start with 'qoif'.");
        if (encoded.Length < QoiFormat.HeaderSize)
            throw new ImageDecodeException("QOI: the header is truncated.");
        var width = BinaryPrimitives.ReadUInt32BigEndian(encoded[4..]);
        var height = BinaryPrimitives.ReadUInt32BigEndian(encoded[8..]);
        var channels = encoded[12];
        var colorSpace = encoded[13];
        if (width == 0 || height == 0)
            throw new ImageDecodeException("QOI: the image has no pixels.");
        if ((ulong)width * height > MaxPixels)
            throw new ImageDecodeException($"QOI: {width} x {height} is more pixels than the format allows.");
        if (channels is not (3 or 4))
            throw new ImageDecodeException($"QOI: {channels} channels is neither 3 nor 4.");
        if (colorSpace > 1)
            throw new ImageDecodeException($"QOI: colour space {colorSpace} is neither 0 nor 1.");
        return ((int)width, (int)height);
    }

    private static void Pixels(ReadOnlySpan<byte> data, Span<byte> rgba)
    {
        Span<byte> index = stackalloc byte[64 * 4];
        index.Clear();
        byte r = 0, g = 0, b = 0, a = 255;
        var at = 0;
        var o = 0;
        while (o < rgba.Length)
        {
            if (at >= data.Length)
                throw new ImageDecodeException("QOI: the pixel data ends before the image does.");
            var op = data[at++];
            if (op == QoiFormat.OpRgb || op == QoiFormat.OpRgba)
            {
                var length = op == QoiFormat.OpRgb ? 3 : 4;
                if (at + length > data.Length)
                    throw new ImageDecodeException("QOI: a pixel is truncated.");
                r = data[at];
                g = data[at + 1];
                b = data[at + 2];
                if (length == 4)
                    a = data[at + 3];
                at += length;
            }
            else
            {
                switch (op >> 6)
                {
                    case 0: // index
                        var slot = (op & 0x3F) * 4;
                        r = index[slot];
                        g = index[slot + 1];
                        b = index[slot + 2];
                        a = index[slot + 3];
                        break;
                    case 1: // diff, each channel -2..1
                        r += (byte)(((op >> 4) & 3) - 2);
                        g += (byte)(((op >> 2) & 3) - 2);
                        b += (byte)((op & 3) - 2);
                        break;
                    case 2: // luma: green -32..31, red and blue -8..7 from green's
                        if (at >= data.Length)
                            throw new ImageDecodeException("QOI: a luma pixel is truncated.");
                        var dg = (op & 0x3F) - 32;
                        var second = data[at++];
                        r += (byte)(dg + ((second >> 4) - 8));
                        g += (byte)dg;
                        b += (byte)(dg + ((second & 0x0F) - 8));
                        break;
                    default: // run of 1..62 of the previous pixel
                        // The reference decoder stores the pixel in the index after a run too: a run that starts the
                        // file puts the initial opaque black there, which a later index op may name.
                        var run = (op & 0x3F) + 1;
                        if (o + run * 4 > rgba.Length)
                            throw new ImageDecodeException("QOI: a run reaches past the end of the image.");
                        for (var i = 1; i < run; i++, o += 4)
                        {
                            rgba[o] = r;
                            rgba[o + 1] = g;
                            rgba[o + 2] = b;
                            rgba[o + 3] = a;
                        }

                        break;
                }
            }

            var hash = QoiFormat.Hash(r, g, b, a) * 4;
            index[hash] = r;
            index[hash + 1] = g;
            index[hash + 2] = b;
            index[hash + 3] = a;
            rgba[o] = r;
            rgba[o + 1] = g;
            rgba[o + 2] = b;
            rgba[o + 3] = a;
            o += 4;
        }
    }
}
