using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Tga;

/// <summary>
///     Decodes Truevision TGA to RGBA: colour-mapped, true-colour and grey images, uncompressed and run-length encoded,
///     from any of the four origins. Alpha is read as ImageMagick reads it: a 32-bit pixel's fourth byte, a 16-bit grey
///     pixel's second, and the top bit of a 15- or 16-bit pixel only when the descriptor names an alpha bit, 1 opaque;
///     none at all when a TGA 2.0 extension area says the image has no alpha, and colours divided by it when the area says
///     they are premultiplied. Five-bit channels widen as
///     <c>v × 255 / 31</c>, truncated, as Pillow widens them.
/// </summary>
public static class TgaDecoder
{
    private const int ExtensionAttributesAt = 494;

    /// <summary>
    ///     Whether the bytes start like a TGA file. The format has no signature: this checks that every header field holds a
    ///     value the format defines, which a file of another format may also do by chance.
    /// </summary>
    public static bool IsTga(ReadOnlySpan<byte> encoded) => TgaHeader.Plausible(encoded);

    /// <summary>The size of the image, from its header.</summary>
    /// <exception cref="ImageDecodeException">The bytes are not a TGA file this decoder reads.</exception>
    public static (int Width, int Height) Identify(ReadOnlySpan<byte> encoded)
    {
        var header = TgaHeader.Read(encoded);
        return (header.Width, header.Height);
    }

    /// <exception cref="ImageDecodeException">The bytes are truncated, corrupt, or not a TGA file this decoder reads.</exception>
    public static PixelBuffer Decode(ReadOnlySpan<byte> encoded)
    {
        var header = TgaHeader.Read(encoded);
        var pixels = (long)header.Width * header.Height;
        // The fewest bytes the pixels can take, checked before the buffer is allocated: every pixel once, or a packet of
        // 128 pixels at most for every header byte and pixel value.
        var smallest = header.RunLength ? (pixels + 127) / 128 * (1 + header.PixelBytes) : pixels * header.PixelBytes;
        if (header.DataOffset > encoded.Length || encoded.Length - header.DataOffset < smallest)
            throw new ImageDecodeException("TGA: the file is truncated.");

        var attributes = Attributes(encoded);
        // 0 no alpha, 1 undefined data to ignore, 2 undefined data to keep: none is alpha. 3 is alpha, 4 premultiplied alpha.
        var alpha = attributes is null or 3 or 4;
        Span<byte> map = header.Kind == 1 ? new byte[header.MapLength * 4] : [];
        if (header.Kind == 1)
            Map(encoded, header, alpha, map);

        var image = new PixelBuffer(header.Width, header.Height);
        try
        {
            Pixels(encoded, header, alpha, map, image);
            if (attributes == 4)
                Unpremultiply(image.Pixels);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // The attributes type of a version 2 extension area, or null when the file has none.
    private static byte? Attributes(ReadOnlySpan<byte> data)
    {
        if (data.Length < 26 || !data[^18..].SequenceEqual("TRUEVISION-XFILE.\0"u8))
            return null;
        var extension = BinaryPrimitives.ReadUInt32LittleEndian(data[^26..]);
        if (extension == 0 || extension + ExtensionAttributesAt >= (ulong)data.Length)
            return null;
        return data[(int)extension + ExtensionAttributesAt];
    }

    // Colours stored multiplied by their alpha, back to straight RGBA, rounded.
    private static void Unpremultiply(Span<byte> rgba)
    {
        for (var i = 0; i < rgba.Length; i += 4)
        {
            int a = rgba[i + 3];
            if (a is 0 or 255)
                continue;
            for (var c = 0; c < 3; c++)
                rgba[i + c] = (byte)Math.Min(255, (rgba[i + c] * 255 + a / 2) / a);
        }
    }

    private static void Map(ReadOnlySpan<byte> data, in TgaHeader header, bool alpha, Span<byte> map)
    {
        var size = header.MapEntryBytes;
        if (header.MapOffset + (long)header.MapLength * size > data.Length)
            throw new ImageDecodeException("TGA: the colour map is truncated.");
        var mapAlpha = alpha && (header.MapDepth == 32 || header.MapDepth == 16 && header.AlphaBits > 0);
        for (var i = 0; i < header.MapLength; i++)
            Colour(data.Slice(header.MapOffset + i * size, size), header.MapDepth, mapAlpha, map.Slice(i * 4, 4));
    }

    private static void Pixels(ReadOnlySpan<byte> data, in TgaHeader header, bool alpha, ReadOnlySpan<byte> map, PixelBuffer image)
    {
        var total = header.Width * header.Height;
        var at = header.DataOffset;
        Span<byte> rgba = stackalloc byte[4];
        var remaining = 0;
        var run = false;
        for (var n = 0; n < total; n++)
        {
            if (header.RunLength)
            {
                if (remaining == 0)
                {
                    // A packet may run past the end of a row: the TGA 1.0 files that do are read as the stream they are.
                    if (at >= data.Length)
                        throw new ImageDecodeException("TGA: the run-length data ends before the image does.");
                    var packet = data[at++];
                    run = (packet & 0x80) != 0;
                    remaining = (packet & 0x7F) + 1;
                    if (run)
                        Next(data, ref at, header, alpha, map, rgba);
                }

                if (!run)
                    Next(data, ref at, header, alpha, map, rgba);
                remaining--;
            }
            else
            {
                Next(data, ref at, header, alpha, map, rgba);
            }

            var row = n / header.Width;
            var column = n % header.Width;
            var y = header.TopDown ? row : header.Height - 1 - row;
            var x = header.RightToLeft ? header.Width - 1 - column : column;
            rgba.CopyTo(image.Row(y).Slice(x * 4, 4));
        }
    }

    private static void Next(ReadOnlySpan<byte> data, ref int at, in TgaHeader header, bool alpha, ReadOnlySpan<byte> map, Span<byte> rgba)
    {
        if (at + header.PixelBytes > data.Length)
            throw new ImageDecodeException("TGA: a pixel is truncated.");
        Pixel(data.Slice(at, header.PixelBytes), header, alpha, map, rgba);
        at += header.PixelBytes;
    }

    private static void Pixel(ReadOnlySpan<byte> source, in TgaHeader header, bool alpha, ReadOnlySpan<byte> map, Span<byte> rgba)
    {
        switch (header.Kind)
        {
            case 1:
                var index = (header.Depth == 8 ? source[0] : BinaryPrimitives.ReadUInt16LittleEndian(source)) - header.MapFirst;
                if (index < 0 || index >= header.MapLength)
                    throw new ImageDecodeException($"TGA: index {index + header.MapFirst} is outside the colour map.");
                map.Slice(index * 4, 4).CopyTo(rgba);
                return;
            case 2:
                Colour(source, header.Depth, alpha && (header.Depth == 32 || header.AlphaBits > 0), rgba);
                return;
            default:
                rgba[0] = rgba[1] = rgba[2] = source[0];
                rgba[3] = header.Depth == 16 && alpha ? source[1] : (byte)255;
                return;
        }
    }

    // One colour of the given depth, stored blue first, into RGBA.
    private static void Colour(ReadOnlySpan<byte> source, int depth, bool alpha, Span<byte> rgba)
    {
        switch (depth)
        {
            case 15 or 16:
                var word = BinaryPrimitives.ReadUInt16LittleEndian(source);
                rgba[0] = (byte)(((word >> 10) & 31) * 255 / 31);
                rgba[1] = (byte)(((word >> 5) & 31) * 255 / 31);
                rgba[2] = (byte)((word & 31) * 255 / 31);
                rgba[3] = !alpha || depth == 15 || (word & 0x8000) != 0 ? (byte)255 : (byte)0;
                return;
            case 24:
                rgba[0] = source[2];
                rgba[1] = source[1];
                rgba[2] = source[0];
                rgba[3] = 255;
                return;
            default:
                rgba[0] = source[2];
                rgba[1] = source[1];
                rgba[2] = source[0];
                rgba[3] = alpha ? source[3] : (byte)255;
                return;
        }
    }
}
