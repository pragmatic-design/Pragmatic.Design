using System.Buffers;
using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Tga;

/// <summary>
///     Writes RGBA as a run-length encoded true-colour TGA (image type 10): 24 bits a pixel when every pixel is opaque, 32
///     with eight alpha bits otherwise; rows bottom to top, as most writers store them; no packet crossing a row, as
///     version 2.0 asks; the version 2.0 footer, without an extension area.
/// </summary>
public static class TgaEncoder
{
    /// <exception cref="ArgumentException">The image is wider or taller than a TGA's 65,535 pixels.</exception>
    public static byte[] Encode(PixelBuffer image)
    {
        using var output = new MemoryStream();
        Write(image, output);
        return output.ToArray();
    }

    /// <exception cref="ArgumentException">The image is wider or taller than a TGA's 65,535 pixels.</exception>
    public static void Write(PixelBuffer image, Stream output)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        if (image.Width > ushort.MaxValue || image.Height > ushort.MaxValue)
            throw new ArgumentException($"A {image.Width} x {image.Height} image is larger than a TGA can describe.", nameof(image));
        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image;
        var bytes = Opaque(rgba.Pixels) ? 3 : 4;

        Span<byte> header = stackalloc byte[TgaHeader.Size];
        header.Clear();
        header[2] = 10;
        BinaryPrimitives.WriteUInt16LittleEndian(header[12..], (ushort)image.Width);
        BinaryPrimitives.WriteUInt16LittleEndian(header[14..], (ushort)image.Height);
        header[16] = (byte)(bytes * 8);
        header[17] = (byte)(bytes == 4 ? 8 : 0);
        output.Write(header);

        // At worst a packet header for every pixel and the pixel itself.
        var buffer = ArrayPool<byte>.Shared.Rent(image.Width * (bytes + 1));
        try
        {
            for (var y = image.Height - 1; y >= 0; y--)
                output.Write(buffer, 0, Row(rgba.Row(y), image.Width, bytes, buffer));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        Span<byte> footer = stackalloc byte[26];
        footer[..8].Clear();
        "TRUEVISION-XFILE.\0"u8.CopyTo(footer[8..]);
        output.Write(footer);
    }

    private static bool Opaque(ReadOnlySpan<byte> rgba)
    {
        for (var i = 3; i < rgba.Length; i += 4)
        {
            if (rgba[i] != 255)
                return false;
        }

        return true;
    }

    // One row as packets: a run of two or more equal pixels repeats one, anything else is written literally.
    private static int Row(ReadOnlySpan<byte> row, int width, int bytes, Span<byte> output)
    {
        var n = 0;
        var x = 0;
        while (x < width)
        {
            var run = 1;
            while (x + run < width && run < 128 && Same(row, x, x + run))
                run++;
            if (run > 1)
            {
                output[n++] = (byte)(0x80 | (run - 1));
                n += Put(row, x, bytes, output[n..]);
                x += run;
                continue;
            }

            // A literal packet runs until two equal pixels start, the row ends, or it holds 128.
            var count = 1;
            while (x + count < width && count < 128 && !(x + count + 1 < width && Same(row, x + count, x + count + 1)))
                count++;
            output[n++] = (byte)(count - 1);
            for (var i = 0; i < count; i++)
                n += Put(row, x + i, bytes, output[n..]);
            x += count;
        }

        return n;
    }

    private static bool Same(ReadOnlySpan<byte> row, int a, int b) => row.Slice(a * 4, 4).SequenceEqual(row.Slice(b * 4, 4));

    private static int Put(ReadOnlySpan<byte> row, int x, int bytes, Span<byte> output)
    {
        output[0] = row[x * 4 + 2];
        output[1] = row[x * 4 + 1];
        output[2] = row[x * 4];
        if (bytes == 4)
            output[3] = row[x * 4 + 3];
        return bytes;
    }
}
