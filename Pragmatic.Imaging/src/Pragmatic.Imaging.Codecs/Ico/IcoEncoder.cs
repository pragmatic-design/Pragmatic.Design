using System.Buffers.Binary;
using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Png;

namespace Pragmatic.Imaging.Codecs.Ico;

/// <summary>
///     Writes an image as an icon of one entry, as Windows' own icons store their sizes: a PNG when a side is 256 pixels,
///     a 32-bit bitmap with its AND mask (transparent where alpha is 0) below that, which every reader since Windows 95
///     shows. Several sizes in one icon are not written: resize and encode each.
/// </summary>
public static class IcoEncoder
{
    private const int BitmapHeaderSize = 40;

    /// <exception cref="ArgumentException">A side of the image is larger than an icon's 256 pixels.</exception>
    public static byte[] Encode(PixelBuffer image)
    {
        using var output = new MemoryStream();
        Write(image, output);
        return output.ToArray();
    }

    /// <exception cref="ArgumentException">A side of the image is larger than an icon's 256 pixels.</exception>
    public static void Write(PixelBuffer image, Stream output)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        if (image.Width > 256 || image.Height > 256)
            throw new ArgumentException($"A {image.Width} x {image.Height} image is larger than an icon's 256 x 256.", nameof(image));
        using var lease = new Rgba8Lease(image);
        var rgba = lease.Image;
        var entry = image.Width == 256 || image.Height == 256 ? Png(rgba) : Bitmap(rgba);

        Span<byte> header = stackalloc byte[IcoEntry.HeaderSize + IcoEntry.Size];
        header.Clear();
        header[2] = 1;
        header[4] = 1;
        var directory = header[IcoEntry.HeaderSize..];
        directory[0] = (byte)(image.Width == 256 ? 0 : image.Width);
        directory[1] = (byte)(image.Height == 256 ? 0 : image.Height);
        BinaryPrimitives.WriteUInt16LittleEndian(directory[4..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(directory[6..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(directory[8..], (uint)entry.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(directory[12..], (uint)header.Length);
        output.Write(header);
        output.Write(entry);
    }

    private static byte[] Png(PixelBuffer rgba)
    {
        using var png = new MemoryStream();
        PngEncoder.Write(rgba, png, CompressionLevel.Optimal);
        return png.ToArray();
    }

    // BITMAPINFOHEADER, then BGRA rows bottom-up, then the AND mask bottom-up, each row padded to four bytes.
    private static byte[] Bitmap(PixelBuffer rgba)
    {
        int width = rgba.Width, height = rgba.Height;
        var maskStride = (width + 31) / 32 * 4;
        var pixelsAt = BitmapHeaderSize;
        var maskAt = pixelsAt + width * 4 * height;
        var bitmap = new byte[maskAt + maskStride * height];
        var span = bitmap.AsSpan();
        BinaryPrimitives.WriteInt32LittleEndian(span, BitmapHeaderSize);
        BinaryPrimitives.WriteInt32LittleEndian(span[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(span[8..], height * 2);
        BinaryPrimitives.WriteUInt16LittleEndian(span[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[14..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], (uint)(width * 4 * height + maskStride * height));
        for (var y = 0; y < height; y++)
        {
            var source = rgba.Row(y);
            var row = span.Slice(pixelsAt + (height - 1 - y) * width * 4, width * 4);
            var mask = span.Slice(maskAt + (height - 1 - y) * maskStride, maskStride);
            for (var x = 0; x < width; x++)
            {
                row[x * 4] = source[x * 4 + 2];
                row[x * 4 + 1] = source[x * 4 + 1];
                row[x * 4 + 2] = source[x * 4];
                row[x * 4 + 3] = source[x * 4 + 3];
                if (source[x * 4 + 3] == 0)
                    mask[x / 8] |= (byte)(0x80 >> (x % 8));
            }
        }

        return bitmap;
    }
}
