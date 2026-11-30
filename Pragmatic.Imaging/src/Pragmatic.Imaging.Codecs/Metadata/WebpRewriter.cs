using System.Buffers.Binary;

namespace Pragmatic.Imaging.Codecs.Metadata;

/// <summary>
///     Copies a WebP with its EXIF and XMP chunks replaced, never decoding the image: every image chunk (VP8, VP8L, ALPH,
///     ANIM, ANMF) comes out byte for byte, in its order.
/// </summary>
/// <remarks>
///     <para>
///         Metadata needs the extended format: a file that is a bare VP8 or VP8L bitstream gets a VP8X header, its canvas
///         read from the bitstream, before its image. The VP8X flags say which of ICC profile, EXIF and XMP the file then
///         carries.
///     </para>
///     <para>
///         EXIF and XMP go after the image data, EXIF first, as the WebP container specification orders them; the EXIF chunk
///         holds the TIFF structure, without JPEG's <c>Exif\0\0</c>.
///     </para>
/// </remarks>
internal static class WebpRewriter
{
    private const byte IccFlag = 0x20, AlphaFlag = 0x10, ExifFlag = 0x08, XmpFlag = 0x04;

    /// <summary>
    ///     The WebP with <paramref name="exif" /> and <paramref name="xmp" /> as its metadata: null keeps the chunk the file
    ///     has, empty removes it. With <paramref name="strip" />, the colour profile stays only if it names it, and every chunk
    ///     that is neither image nor named metadata goes.
    /// </summary>
    /// <exception cref="ImageDecodeException">The file is not a RIFF WebP, or a chunk runs past its end.</exception>
    public static byte[] Write(ReadOnlySpan<byte> webp, byte[]? exif, byte[]? xmp, KeptMetadata? strip = null)
    {
        var chunks = Chunks(webp);
        exif ??= Data(webp, chunks, "EXIF"u8) ?? [];
        xmp ??= Data(webp, chunks, "XMP "u8) ?? [];

        var kept = new List<Chunk>();
        var vp8x = -1;
        var icc = false;
        for (var i = 0; i < chunks.Count; i++)
        {
            var chunk = chunks[i];
            if (Is(webp, chunk, "VP8X"u8))
                vp8x = i;
            else if (!Is(webp, chunk, "EXIF"u8) && !Is(webp, chunk, "XMP "u8) && (strip is not { } keep || Keeps(webp, chunk, keep)))
            {
                kept.Add(chunk);
                icc |= Is(webp, chunk, "ICCP"u8);
            }
        }

        var extended = vp8x >= 0 || exif.Length > 0 || xmp.Length > 0;

        using var output = new MemoryStream(webp.Length + exif.Length + xmp.Length + 64);
        output.Write("RIFF\0\0\0\0WEBP"u8);
        if (extended)
        {
            var header = vp8x >= 0 ? webp.Slice(chunks[vp8x].Offset + 8, 10).ToArray() : Canvas(webp, kept);
            header[0] = (byte)(header[0] & ~(IccFlag | ExifFlag | XmpFlag));
            if (icc)
                header[0] |= IccFlag;
            if (exif.Length > 0)
                header[0] |= ExifFlag;
            if (xmp.Length > 0)
                header[0] |= XmpFlag;
            WriteChunk(output, "VP8X"u8, header);
        }

        foreach (var chunk in kept)
            output.Write(webp.Slice(chunk.Offset, chunk.Length));
        if (exif.Length > 0)
            WriteChunk(output, "EXIF"u8, exif);
        if (xmp.Length > 0)
            WriteChunk(output, "XMP "u8, xmp);

        var file = output.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(file.Length - 8));
        return file;
    }

    // Each chunk after the 12-byte header: where it starts and its length with its header and padding.
    private static List<Chunk> Chunks(ReadOnlySpan<byte> webp)
    {
        if (webp.Length < 12 || !webp.StartsWith("RIFF"u8) || !webp.Slice(8, 4).SequenceEqual("WEBP"u8))
            throw new ImageDecodeException("The file is not a RIFF WebP.");
        var chunks = new List<Chunk>();
        for (var at = 12; at < webp.Length;)
        {
            if (at + 8 > webp.Length)
                throw new ImageDecodeException("A WebP chunk header runs past the end of the file.");
            var size = BinaryPrimitives.ReadUInt32LittleEndian(webp[(at + 4)..]);
            if (size > (uint)(webp.Length - at - 8))
                throw new ImageDecodeException("A WebP chunk runs past the end of the file.");
            // The pad byte after an odd size may be missing at the very end; the chunk is copied as far as the file goes.
            var length = (int)Math.Min(8 + size + (size & 1), (uint)(webp.Length - at));
            chunks.Add(new Chunk(at, length, (int)size));
            at += length;
        }

        return chunks;
    }

    private static bool Is(ReadOnlySpan<byte> webp, Chunk chunk, ReadOnlySpan<byte> fourCc) => webp.Slice(chunk.Offset, 4).SequenceEqual(fourCc);

    private static byte[]? Data(ReadOnlySpan<byte> webp, List<Chunk> chunks, ReadOnlySpan<byte> fourCc)
    {
        foreach (var chunk in chunks)
        {
            if (Is(webp, chunk, fourCc))
                return webp.Slice(chunk.Offset + 8, chunk.Size).ToArray();
        }

        return null;
    }

    // What a strip keeps: the image, and the colour profile when asked.
    private static bool Keeps(ReadOnlySpan<byte> webp, Chunk chunk, KeptMetadata keep) =>
        Is(webp, chunk, "ICCP"u8) ? keep.HasFlag(KeptMetadata.ColourProfile)
        : Is(webp, chunk, "VP8 "u8) || Is(webp, chunk, "VP8L"u8) || Is(webp, chunk, "ALPH"u8) || Is(webp, chunk, "ANIM"u8) || Is(webp, chunk, "ANMF"u8);

    // A VP8X payload for a bare bitstream: flags, three reserved bytes, the canvas width and height less one, 24 bits each.
    private static byte[] Canvas(ReadOnlySpan<byte> webp, List<Chunk> chunks)
    {
        foreach (var chunk in chunks)
        {
            var data = webp.Slice(chunk.Offset + 8, chunk.Size);
            int width, height;
            var alpha = false;
            if (Is(webp, chunk, "VP8 "u8) && data.Length >= 10 && data[3] == 0x9D && data[4] == 0x01 && data[5] == 0x2A)
            {
                width = BinaryPrimitives.ReadUInt16LittleEndian(data[6..]) & 0x3FFF;
                height = BinaryPrimitives.ReadUInt16LittleEndian(data[8..]) & 0x3FFF;
            }
            else if (Is(webp, chunk, "VP8L"u8) && data.Length >= 5 && data[0] == 0x2F)
            {
                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[1..]);
                width = (int)(bits & 0x3FFF) + 1;
                height = (int)((bits >> 14) & 0x3FFF) + 1;
                alpha = ((bits >> 28) & 1) == 1;
            }
            else
            {
                continue;
            }

            var header = new byte[10];
            header[0] = alpha ? AlphaFlag : (byte)0;
            WriteUInt24(header.AsSpan(4), width - 1);
            WriteUInt24(header.AsSpan(7), height - 1);
            return header;
        }

        throw new ImageDecodeException("The WebP has no VP8 or VP8L bitstream to take its canvas from.");
    }

    private static void WriteUInt24(Span<byte> span, int value)
    {
        span[0] = (byte)value;
        span[1] = (byte)(value >> 8);
        span[2] = (byte)(value >> 16);
    }

    private static void WriteChunk(Stream output, ReadOnlySpan<byte> fourCc, ReadOnlySpan<byte> data)
    {
        Span<byte> size = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)data.Length);
        output.Write(fourCc);
        output.Write(size);
        output.Write(data);
        if (data.Length % 2 == 1)
            output.WriteByte(0);
    }

    private readonly record struct Chunk(int Offset, int Length, int Size);
}
