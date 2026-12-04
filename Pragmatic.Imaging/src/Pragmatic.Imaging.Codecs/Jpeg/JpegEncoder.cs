using System.Buffers;
using System.Buffers.Binary;
using Pragmatic.Imaging.Codecs.Color;

namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     8-bit RGBA to a baseline JPEG: YCbCr, 4:4:4 or 4:2:0 as <see cref="ChromaSubsampling" /> chooses (by
///     default 4:4:4 from quality 85 up), and the quantisation tables of Annex K scaled for the quality.
///     With optimised coding (the default) the Huffman tables are fitted to the file: the
///     coefficients are walked once into a compact stream of symbols, counted as they go, the tables are
///     built from the counts, and the stream is written through them. Without, the standard tables of
///     Annex K.3 are used and the symbols go straight to the output in one pass: faster, a somewhat
///     larger file.
/// </summary>
public static class JpegEncoder
{
    /// <param name="image">The pixels, read as the colours <paramref name="profile" /> describes, or as sRGB without one.</param>
    /// <param name="output">Where the file is written.</param>
    /// <param name="quality">1 to 100, on libjpeg's scale.</param>
    /// <param name="optimizeCoding">Huffman tables fitted to the file, or the standard ones of Annex K.3.</param>
    /// <param name="profile">An RGB profile to embed in <c>APP2 ICC_PROFILE</c> segments, or null for none.</param>
    /// <param name="chroma">How the chroma planes are sampled; <see cref="ChromaSubsampling.Auto" /> decides by the quality.</param>
    /// <exception cref="ArgumentException"><paramref name="profile" /> is not RGB, or too large for 255 segments.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chroma" /> is not one of the enumeration's values.</exception>
    public static void Write(PixelBuffer image, Stream output, int quality = 85, bool optimizeCoding = true, IccProfile? profile = null,
        ChromaSubsampling chroma = ChromaSubsampling.Auto) =>
        Write(image, output, quality, optimizeCoding, profile, chroma, ArrayPool<JpegCountingEmitter.Symbol>.Shared);

    /// <summary>As the public overload, with the symbol stream of optimised coding rented from <paramref name="symbols" />, which the tests count.</summary>
    internal static void Write(PixelBuffer image, Stream output, int quality, bool optimizeCoding, IccProfile? profile, ChromaSubsampling chroma,
        ArrayPool<JpegCountingEmitter.Symbol> symbols)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(output);
        var fullChroma = IsFullChroma(chroma, quality);
        if (profile is not null)
            JpegProfileSegments.Check(profile);
        using var lease = new Rgba8Lease(image);
        image = lease.Image;

        var (lumaQuant, chromaQuant) = JpegQuantization.ForQuality(quality);
        using var planes = JpegPlanes.From(image, fullChroma);

        if (optimizeCoding)
            WriteOptimized(planes, image, output, lumaQuant, chromaQuant, profile, symbols);
        else
            WriteSinglePass(planes, image, output, lumaQuant, chromaQuant, profile);

        output.Write([0xFF, JpegMarker.Eoi]);
    }

    /// <summary>The quality from which <see cref="ChromaSubsampling.Auto" /> keeps chroma for every pixel.</summary>
    internal const int FullChromaFromQuality = 85;

    /// <summary>Whether <paramref name="chroma" /> at <paramref name="quality" /> writes 4:4:4.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="chroma" /> is not one of the enumeration's values.</exception>
    internal static bool IsFullChroma(ChromaSubsampling chroma, int quality) => chroma switch
    {
        ChromaSubsampling.Auto => quality >= FullChromaFromQuality,
        ChromaSubsampling.Full => true,
        ChromaSubsampling.Half => false,
        _ => throw new ArgumentOutOfRangeException(nameof(chroma), chroma, "Not a chroma subsampling."),
    };

    private static void WriteOptimized(JpegPlanes planes, PixelBuffer image, Stream output, byte[] lumaQuant, byte[] chromaQuant, IccProfile? profile, ArrayPool<JpegCountingEmitter.Symbol> symbols)
    {
        var dcLuma = new JpegHuffmanBuilder();
        var acLuma = new JpegHuffmanBuilder();
        var dcChroma = new JpegHuffmanBuilder();
        var acChroma = new JpegHuffmanBuilder();
        // A plain local, not a using one: Walk takes it by reference, which a using variable cannot be.
        var emitter = new JpegCountingEmitter(symbols, dcLuma, acLuma, dcChroma, acChroma);
        try
        {
            Span<int> predictors = stackalloc int[3];
            Walk(planes, lumaQuant, chromaQuant, predictors, ref emitter);
            WriteFitted(output, image.Width, image.Height, planes.FullChroma, lumaQuant, chromaQuant, profile, emitter, dcLuma, acLuma, dcChroma, acChroma);
        }
        finally
        {
            emitter.Dispose();
        }
    }

    /// <summary>The headers with the tables fitted to the counts, then the symbol stream through them: optimised coding's second pass.</summary>
    internal static void WriteFitted(Stream output, int width, int height, bool fullChroma, byte[] lumaQuant, byte[] chromaQuant, IccProfile? profile,
        in JpegCountingEmitter emitter, JpegHuffmanBuilder dcLuma, JpegHuffmanBuilder acLuma, JpegHuffmanBuilder dcChroma, JpegHuffmanBuilder acChroma)
    {
        var tables = (dcLuma.Build(), acLuma.Build(), dcChroma.Build(), acChroma.Build());
        Span<uint> codes = stackalloc uint[4 * 256];
        JpegEncodingTable.Flatten(tables.Item1, tables.Item2, tables.Item3, tables.Item4, codes);

        WriteHeaders(output, width, height, fullChroma, lumaQuant, chromaQuant, tables.Item1, tables.Item2, tables.Item3, tables.Item4, profile);
        var writer = new JpegBitWriter(output);
        emitter.WriteStream(writer, codes);
        writer.Finish();
    }

    private static void WriteSinglePass(JpegPlanes planes, PixelBuffer image, Stream output, byte[] lumaQuant, byte[] chromaQuant, IccProfile? profile)
    {
        WriteStandardHeaders(output, image.Width, image.Height, planes.FullChroma, lumaQuant, chromaQuant, profile);
        var writer = new JpegBitWriter(output);
        var emitter = new JpegDirectEmitter(writer, JpegStandardHuffmanTables.Flattened);
        Span<int> predictors = stackalloc int[3];
        Walk(planes, lumaQuant, chromaQuant, predictors, ref emitter);
        writer.Finish();
    }

    /// <summary>The headers of a single pass: the standard tables of Annex K.3.</summary>
    internal static void WriteStandardHeaders(Stream output, int width, int height, bool fullChroma, byte[] lumaQuant, byte[] chromaQuant, IccProfile? profile) =>
        WriteHeaders(output, width, height, fullChroma, lumaQuant, chromaQuant,
            JpegStandardHuffmanTables.DcLuma, JpegStandardHuffmanTables.AcLuma, JpegStandardHuffmanTables.DcChroma, JpegStandardHuffmanTables.AcChroma, profile);

    /// <summary>
    ///     Every block of <paramref name="planes" /> in scan order: transform, quantise, and hand to the emitter with its non-zero mask.
    ///     <paramref name="predictors" /> are the DC predictors of Y, Cb and Cr, carried from the planes before when they are a band.
    /// </summary>
    internal static void Walk<TEmitter>(JpegPlanes planes, byte[] lumaQuant, byte[] chromaQuant, Span<int> predictors, ref TEmitter emitter)
        where TEmitter : struct, IJpegBlockEmitter
    {
        Span<float> lumaReciprocals = stackalloc float[64];
        Span<float> chromaReciprocals = stackalloc float[64];
        if (JpegForwardDctAvx2.IsSupported)
        {
            JpegForwardDctAvx2.BuildReciprocals(lumaQuant, lumaReciprocals);
            JpegForwardDctAvx2.BuildReciprocals(chromaQuant, chromaReciprocals);
        }

        Span<float> dct = stackalloc float[64];
        Span<short> block = stackalloc short[64];
        if (planes.FullChroma)
        {
            // An MCU of 8×8: one block of each component, at the same place in every plane.
            for (var mcuY = 0; mcuY < planes.McusPerColumn; mcuY++)
            {
                for (var mcuX = 0; mcuX < planes.McusPerLine; mcuX++)
                {
                    var lumaOffset = mcuY * 8 * planes.LumaStride + mcuX * 8;
                    var mask = Quantize(planes.Luma.AsSpan(lumaOffset), planes.LumaStride, lumaQuant, lumaReciprocals, dct, block);
                    emitter.Emit(block, mask, ref predictors[0], 0);
                    var offset = mcuY * 8 * planes.ChromaStride + mcuX * 8;
                    var maskCb = Quantize(planes.Cb.AsSpan(offset), planes.ChromaStride, chromaQuant, chromaReciprocals, dct, block);
                    emitter.Emit(block, maskCb, ref predictors[1], 1);
                    var maskCr = Quantize(planes.Cr.AsSpan(offset), planes.ChromaStride, chromaQuant, chromaReciprocals, dct, block);
                    emitter.Emit(block, maskCr, ref predictors[2], 1);
                }
            }

            return;
        }

        for (var mcuY = 0; mcuY < planes.McusPerColumn; mcuY++)
        {
            for (var mcuX = 0; mcuX < planes.McusPerLine; mcuX++)
            {
                for (var v = 0; v < 2; v++)
                {
                    for (var h = 0; h < 2; h++)
                    {
                        var offset = (mcuY * 16 + v * 8) * planes.LumaStride + mcuX * 16 + h * 8;
                        var mask = Quantize(planes.Luma.AsSpan(offset), planes.LumaStride, lumaQuant, lumaReciprocals, dct, block);
                        emitter.Emit(block, mask, ref predictors[0], 0);
                    }
                }

                var chromaOffset = mcuY * 8 * planes.ChromaStride + mcuX * 8;
                var maskCb = Quantize(planes.Cb.AsSpan(chromaOffset), planes.ChromaStride, chromaQuant, chromaReciprocals, dct, block);
                emitter.Emit(block, maskCb, ref predictors[1], 1);
                var maskCr = Quantize(planes.Cr.AsSpan(chromaOffset), planes.ChromaStride, chromaQuant, chromaReciprocals, dct, block);
                emitter.Emit(block, maskCr, ref predictors[2], 1);
            }
        }
    }

    /// <summary>
    ///     Transforms and quantises one block into the transposed layout of <see cref="JpegForwardDctAvx2" />
    ///     (coefficient (v, u) at u·8 + v); returns the mask of its non-zero coefficients with bit k
    ///     standing for zigzag position k, so that the symbols can be read off the set bits without a
    ///     walk over the zeros.
    /// </summary>
    private static ulong Quantize(ReadOnlySpan<byte> samples, int stride, byte[] quant, ReadOnlySpan<float> reciprocals, Span<float> dct, Span<short> block)
    {
        if (JpegForwardDctAvx2.IsSupported)
        {
            JpegForwardDctAvx2.TransformAndQuantize(samples, stride, reciprocals, block);
        }
        else
        {
            JpegForwardDct.Transform(samples, stride, dct);
            for (var v = 0; v < 8; v++)
            {
                for (var u = 0; u < 8; u++)
                    block[u * 8 + v] = (short)MathF.Round(dct[v * 8 + u] / quant[v * 8 + u], MidpointRounding.ToEven);
            }
        }

        var blockOrder = JpegForwardDctAvx2.IsSupported ? JpegForwardDctAvx2.NonZeroMask(block) : ScalarNonZeroMask(block);
        return JpegCoefficientCoding.ToZigzagOrder(blockOrder);
    }

    private static ulong ScalarNonZeroMask(ReadOnlySpan<short> block)
    {
        ulong mask = 0;
        for (var i = 0; i < 64; i++)
        {
            if (block[i] != 0)
                mask |= 1UL << i;
        }

        return mask;
    }

    private static void WriteHeaders(Stream output, int width, int height, bool fullChroma, byte[] lumaQuant, byte[] chromaQuant,
        JpegEncodingTable dcLuma, JpegEncodingTable acLuma, JpegEncodingTable dcChroma, JpegEncodingTable acChroma, IccProfile? profile)
    {
        output.Write([0xFF, JpegMarker.Soi]);

        // APP0: JFIF 1.01, no density, no thumbnail.
        WriteSegment(output, JpegMarker.App0, [(byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        if (profile is not null)
            JpegProfileSegments.Write(output, profile);

        var zigzag = JpegMarker.Zigzag;
        Span<byte> dqt = stackalloc byte[2 * 65];
        dqt[0] = 0x00;
        dqt[65] = 0x01;
        for (var k = 0; k < 64; k++)
        {
            dqt[1 + k] = lumaQuant[zigzag[k]];
            dqt[66 + k] = chromaQuant[zigzag[k]];
        }

        WriteSegment(output, JpegMarker.Dqt, dqt);

        Span<byte> sof = stackalloc byte[15];
        sof[0] = 8;
        BinaryPrimitives.WriteUInt16BigEndian(sof[1..], (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(sof[3..], (ushort)width);
        sof[5] = 3;
        // Luma's sampling factors: 2×2 against the chroma's 1×1 at 4:2:0, 1×1 like them at 4:4:4.
        sof[6] = 1; sof[7] = fullChroma ? (byte)0x11 : (byte)0x22; sof[8] = 0;
        sof[9] = 2; sof[10] = 0x11; sof[11] = 1;
        sof[12] = 3; sof[13] = 0x11; sof[14] = 1;
        WriteSegment(output, JpegMarker.Sof0, sof);

        // One DHT segment with the four tables: a class/id byte, 16 counts and the symbols for each.
        var dhtLength = 2 + 4 * 17 + dcLuma.Symbols.Length + acLuma.Symbols.Length + dcChroma.Symbols.Length + acChroma.Symbols.Length;
        Span<byte> dhtHead = stackalloc byte[4];
        dhtHead[0] = 0xFF;
        dhtHead[1] = JpegMarker.Dht;
        BinaryPrimitives.WriteUInt16BigEndian(dhtHead[2..], (ushort)dhtLength);
        output.Write(dhtHead);
        WriteTable(output, 0x00, dcLuma);
        WriteTable(output, 0x10, acLuma);
        WriteTable(output, 0x01, dcChroma);
        WriteTable(output, 0x11, acChroma);

        WriteSegment(output, JpegMarker.Sos, [3, 1, 0x00, 2, 0x11, 3, 0x11, 0, 63, 0]);
    }

    private static void WriteTable(Stream output, byte classAndId, JpegEncodingTable table)
    {
        output.WriteByte(classAndId);
        output.Write(table.Counts);
        output.Write(table.Symbols);
    }

    private static void WriteSegment(Stream output, byte marker, ReadOnlySpan<byte> payload)
    {
        Span<byte> head = stackalloc byte[4];
        head[0] = 0xFF;
        head[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(head[2..], (ushort)(payload.Length + 2));
        output.Write(head);
        output.Write(payload);
    }
}
