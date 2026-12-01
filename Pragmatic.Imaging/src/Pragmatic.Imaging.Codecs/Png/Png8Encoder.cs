using System.Buffers;
using System.IO.Compression;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Codecs.Png;

/// <summary>
///     Pixels to an indexed PNG of at most 256 colours (PNG8): a <c>PLTE</c>, a <c>tRNS</c> with the alpha of the entries that
///     are not opaque, and one index a pixel, at 1, 2, 4 or 8 bits, the fewest that hold the palette. An image of at most 256
///     colours, alpha counted, is written without loss; more are quantized as <see cref="Png8Palette" /> says, where a
///     translucent pixel is drawn opaque. The rows are not filtered, as libpng advises for a palette: the indices of
///     neighbours are not close in value the way samples are.
/// </summary>
public static class Png8Encoder
{
    /// <param name="image">The pixels, read as the colours <paramref name="profile" /> describes, or as sRGB without one.</param>
    /// <param name="output">Where the file is written.</param>
    /// <param name="dither">Whether to diffuse the quantization error (Floyd-Steinberg) when the image has more than 256 colours.</param>
    /// <param name="level">The deflate level of the indices.</param>
    /// <param name="profile">An RGB profile to embed in an <c>iCCP</c> chunk, or null for none.</param>
    /// <exception cref="ArgumentException"><paramref name="profile" /> is not an RGB profile, the only kind a palette image carries.</exception>
    public static void Write(PixelBuffer image, Stream output, bool dither = false, CompressionLevel level = CompressionLevel.Optimal,
        IccProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        if (profile is not null)
            PngProfileChunk.Check(profile, PngColorType.Palette);

        using var lease = new Rgba8Lease(image);
        image = lease.Image;
        var pixels = image.Width * image.Height;
        var indices = ArrayPool<byte>.Shared.Rent(pixels);
        try
        {
            Span<byte> palette = stackalloc byte[256 * 3];
            Span<byte> alphas = stackalloc byte[256];
            var all = indices.AsSpan(0, pixels);
            var entries = Png8Palette.Build(image.Pixels, image.Width, dither, palette, alphas, all);
            var translucent = Png8Palette.TranslucentFirst(palette, alphas, entries, all);
            var depth = entries <= 2 ? 1 : entries <= 4 ? 2 : entries <= 16 ? 4 : 8;

            output.Write(PngEncoder.Signature);
            PngEncoder.WriteHeader(output, image.Width, image.Height, PngColorType.Palette, depth);
            if (profile is not null)
                PngProfileChunk.Write(output, profile);
            PngChunkWriter.Write(output, PngChunk.Plte, palette[..(entries * 3)]);
            if (translucent > 0)
                PngChunkWriter.Write(output, PngChunk.Trns, alphas[..translucent]);
            WriteIndices(output, all, image.Width, image.Height, depth, level);
            PngChunkWriter.Write(output, PngChunk.Iend, ReadOnlySpan<byte>.Empty);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(indices);
        }
    }

    /// <inheritdoc cref="Write" />
    public static byte[] Encode(PixelBuffer image, bool dither = false, CompressionLevel level = CompressionLevel.Optimal, IccProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(image);

        // Half a byte a pixel, as the GIF encoder reserves: room for a photograph's file, so the stream does not grow by copies.
        using var output = new MemoryStream(image.Width * image.Height / 2 + 1024);
        Write(image, output, dither, level, profile);
        return output.ToArray();
    }

    // Each row behind filter type 0, its indices packed most significant bits first, the last byte padded with zeros.
    private static void WriteIndices(Stream output, ReadOnlySpan<byte> indices, int width, int height, int depth, CompressionLevel level)
    {
        var rowBytes = 1 + (int)(((long)width * depth + 7) / 8);
        var row = ArrayPool<byte>.Shared.Rent(rowBytes);
        try
        {
            using var idat = new PngIdatWriter(output);
            using (var deflater = new ZLibStream(idat, level, leaveOpen: true))
            {
                var perByte = 8 / depth;
                for (var y = 0; y < height; y++)
                {
                    var line = indices.Slice(y * width, width);
                    var packed = row.AsSpan(0, rowBytes);
                    packed.Clear();
                    if (depth == 8)
                    {
                        line.CopyTo(packed[1..]);
                    }
                    else
                    {
                        for (var x = 0; x < width; x++)
                            packed[1 + x / perByte] |= (byte)(line[x] << (8 - depth * (x % perByte + 1)));
                    }

                    deflater.Write(packed);
                }
            }

            idat.Finish();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }
}
