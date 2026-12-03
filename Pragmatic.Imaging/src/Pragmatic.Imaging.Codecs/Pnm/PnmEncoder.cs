using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Pragmatic.Imaging.Codecs.Pnm;

/// <summary>
///     Writes a binary PGM (P5) when every pixel is grey, and a binary PPM (P6) otherwise: at 16 bits, maxval 65,535, from
///     <see cref="PixelFormat.Gray16" />, <see cref="PixelFormat.Rgb16" /> and <see cref="PixelFormat.Rgba16" />, at 8 bits
///     from every other format. The formats have no alpha: it is dropped, the colour under it kept.
/// </summary>
public static class PnmEncoder
{
    public static byte[] Encode(PixelBuffer image)
    {
        using var output = new MemoryStream();
        Write(image, output);
        return output.ToArray();
    }

    public static void Write(PixelBuffer image, Stream output)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        switch (image.Format)
        {
            case PixelFormat.Gray16:
                Deep(image, output, channels: 1, stride: 1);
                return;
            case PixelFormat.Rgb16:
                Deep(image, output, channels: 3, stride: 3);
                return;
            case PixelFormat.Rgba16:
                Deep(image, output, channels: Grey16(image) ? 1 : 3, stride: 4);
                return;
            default:
                Shallow(image, output);
                return;
        }
    }

    private static void Shallow(PixelBuffer image, Stream output)
    {
        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image;
        var grey = Grey8(rgba);
        var channels = grey ? 1 : 3;
        Header(output, grey ? '5' : '6', image.Width, image.Height, 255);
        var buffer = ArrayPool<byte>.Shared.Rent(image.Width * channels);
        try
        {
            for (var y = 0; y < image.Height; y++)
            {
                var row = rgba.Row(y);
                for (var x = 0; x < image.Width; x++)
                {
                    for (var c = 0; c < channels; c++)
                        buffer[x * channels + c] = row[x * 4 + c];
                }

                output.Write(buffer, 0, image.Width * channels);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    // 16-bit samples, little-endian in the buffer, big-endian in the file; stride is the samples a pixel holds.
    private static void Deep(PixelBuffer image, Stream output, int channels, int stride)
    {
        Header(output, channels == 1 ? '5' : '6', image.Width, image.Height, 65535);
        var buffer = ArrayPool<byte>.Shared.Rent(image.Width * channels * 2);
        try
        {
            for (var y = 0; y < image.Height; y++)
            {
                var row = image.Row(y);
                for (var x = 0; x < image.Width; x++)
                {
                    for (var c = 0; c < channels; c++)
                    {
                        var sample = BinaryPrimitives.ReadUInt16LittleEndian(row[((x * stride + c) * 2)..]);
                        BinaryPrimitives.WriteUInt16BigEndian(buffer.AsSpan((x * channels + c) * 2), sample);
                    }
                }

                output.Write(buffer, 0, image.Width * channels * 2);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void Header(Stream output, char kind, int width, int height, int max) =>
        output.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"P{kind}\n{width} {height}\n{max}\n")));

    private static bool Grey8(PixelBuffer rgba)
    {
        var pixels = rgba.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] != pixels[i + 1] || pixels[i] != pixels[i + 2])
                return false;
        }

        return true;
    }

    private static bool Grey16(PixelBuffer rgba16)
    {
        var pixels = rgba16.Pixels;
        for (var i = 0; i < pixels.Length; i += 8)
        {
            if (!pixels.Slice(i, 2).SequenceEqual(pixels.Slice(i + 2, 2)) || !pixels.Slice(i, 2).SequenceEqual(pixels.Slice(i + 4, 2)))
                return false;
        }

        return true;
    }
}
