using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Ico;

/// <summary>
///     The bitmap of an icon entry: a BITMAPINFOHEADER without the file header, twice the image's height because the
///     colour rows are followed by the AND mask, both bottom-up. 1, 4 and 8 bits through a palette, 24 and 32 bits
///     direct, uncompressed. A 32-bit bitmap carries its alpha; one whose alpha is zero everywhere, as some old writers
///     left it, and every shallower one, take their transparency from the mask, where a 1 is transparent.
/// </summary>
internal static class IcoBitmap
{
    public static PixelBuffer Decode(ReadOnlySpan<byte> data)
    {
        if (data.Length < 40)
            throw new ImageDecodeException("ICO: an image's bitmap header is truncated.");
        var headerSize = BinaryPrimitives.ReadInt32LittleEndian(data);
        var width = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        var doubled = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        var bits = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
        var compression = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        var coloursUsed = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        if (headerSize < 40 || headerSize > data.Length)
            throw new ImageDecodeException($"ICO: a bitmap header of {headerSize} bytes is not one this decoder reads.");
        // The directory names 256 pixels at most; 1,024 leaves room for the larger bitmaps some writers store, and keeps a
        // corrupt header from asking for a large buffer.
        if (width is < 1 or > 1024 || doubled < 2 || doubled / 2 > 1024)
            throw new ImageDecodeException($"ICO: a bitmap of {width} x {doubled / 2} is not one this decoder reads.");
        if (compression != 0)
            throw new ImageDecodeException($"ICO: bitmap compression {compression} is not read.");
        if (bits is not (1 or 4 or 8 or 24 or 32))
            throw new ImageDecodeException($"ICO: a bitmap of {bits} bits a pixel is not one this decoder reads.");

        var height = doubled / 2;
        var paletteSize = bits <= 8 ? (coloursUsed == 0 || coloursUsed > 1u << bits ? 1 << bits : (int)coloursUsed) : 0;
        var paletteAt = headerSize;
        var pixelsAt = paletteAt + paletteSize * 4;
        var stride = (width * bits + 31) / 32 * 4;
        var maskAt = pixelsAt + stride * height;
        var maskStride = (width + 31) / 32 * 4;
        if ((long)maskAt > data.Length)
            throw new ImageDecodeException("ICO: an image's pixels are truncated.");
        var hasMask = (long)maskAt + maskStride * height <= data.Length;

        var image = new PixelBuffer(width, height);
        try
        {
            var palette = data.Slice(paletteAt, paletteSize * 4);
            var anyAlpha = false;
            for (var y = 0; y < height; y++)
            {
                var source = data.Slice(pixelsAt + (height - 1 - y) * stride, stride);
                var target = image.Row(y);
                for (var x = 0; x < width; x++)
                {
                    var o = x * 4;
                    if (bits == 32)
                    {
                        target[o] = source[x * 4 + 2];
                        target[o + 1] = source[x * 4 + 1];
                        target[o + 2] = source[x * 4];
                        target[o + 3] = source[x * 4 + 3];
                        anyAlpha |= source[x * 4 + 3] != 0;
                    }
                    else if (bits == 24)
                    {
                        target[o] = source[x * 3 + 2];
                        target[o + 1] = source[x * 3 + 1];
                        target[o + 2] = source[x * 3];
                        target[o + 3] = 255;
                    }
                    else
                    {
                        var index = Index(source, x, bits);
                        if (index >= paletteSize)
                            throw new ImageDecodeException($"ICO: index {index} is outside the palette of {paletteSize}.");
                        target[o] = palette[index * 4 + 2];
                        target[o + 1] = palette[index * 4 + 1];
                        target[o + 2] = palette[index * 4];
                        target[o + 3] = 255;
                    }
                }
            }

            if ((bits < 32 || !anyAlpha) && hasMask)
                Mask(data.Slice(maskAt, maskStride * height), maskStride, image);
            else if (bits == 32 && !anyAlpha)
                Opaque(image);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static int Index(ReadOnlySpan<byte> row, int x, int bits) => bits switch
    {
        8 => row[x],
        4 => (row[x / 2] >> (x % 2 == 0 ? 4 : 0)) & 0x0F,
        _ => (row[x / 8] >> (7 - x % 8)) & 1,
    };

    private static void Opaque(PixelBuffer image)
    {
        var pixels = image.Pixels;
        for (var i = 3; i < pixels.Length; i += 4)
            pixels[i] = 255;
    }

    private static void Mask(ReadOnlySpan<byte> mask, int stride, PixelBuffer image)
    {
        for (var y = 0; y < image.Height; y++)
        {
            var row = mask.Slice((image.Height - 1 - y) * stride, stride);
            var target = image.Row(y);
            for (var x = 0; x < image.Width; x++)
                target[x * 4 + 3] = (row[x / 8] & (0x80 >> (x % 8))) != 0 ? (byte)0 : (byte)255;
        }
    }
}
