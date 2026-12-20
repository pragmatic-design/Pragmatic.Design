using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     The lossless encoder (RFC 9649), at two levels. An image of more than 256 colours, by default: subtract
///     green, predict every pixel from the one above, and prefix-code the residues, with runs of a repeated pixel
///     written as backward references of distance 1. That is the shape of the encoder the native library used
///     (image-webp 0.2.4), with every stage over the whole image a vector at a time, and it is held to that
///     library's time. At the smallest size, each 16 × 16 block is predicted with the mode its residues are
///     smallest in, and a colour cache codes a recent colour as one symbol: held to libwebp's file at its default
///     effort, and to its time. An image of 256 colours or fewer is written with the colour-indexing transform at
///     either level.
/// </summary>
internal static class Vp8LEncoder
{
    /// <summary>
    ///     Writes the <c>VP8L</c> payload of <paramref name="image" /> to <paramref name="writer" />; without
    ///     <paramref name="header" />, the stream an <c>ALPH</c> chunk holds, whose dimensions are the frame's;
    ///     with <paramref name="smallest" />, a block predictor and a colour cache for a smaller file.
    /// </summary>
    public static void Encode(PixelBuffer image, Vp8LBitWriter writer, bool header = true, bool smallest = false)
    {
        Span<uint> palette = stackalloc uint[Vp8LPalette.MaxColours];
        var colours = Vp8LPalette.Collect(image.Pixels, palette);
        if (colours == 0)
        {
            EncodePredicted(image, writer, header, smallest);
            return;
        }

        // On a small image the colour table can cost more than it saves, and writing it both ways
        // costs little there: the shorter is kept. A large one always gains from the table.
        if (image.Width * image.Height >= SmallImagePixels)
        {
            EncodeIndexed(image, palette[..colours], writer, header);
            return;
        }

        using var indexed = new Vp8LBitWriter(image.ByteLength / 2);
        EncodeIndexed(image, palette[..colours], indexed, header);
        indexed.Flush();
        using var predicted = new Vp8LBitWriter(image.ByteLength / 2);
        EncodePredicted(image, predicted, header, smallest);
        predicted.Flush();
        writer.WriteBytes(indexed.Written.Length <= predicted.Written.Length ? indexed.Written : predicted.Written);
    }

    /// <summary>
    ///     More than 256 colours. At the smallest size a small image is also written the fast way, and the shorter kept: the mode
    ///     image and the longer codes can cost more than they save on a few thousand pixels (a 256 × 64 gradient took 382 bytes
    ///     one way and 170 the other).
    /// </summary>
    private static void EncodePredicted(PixelBuffer image, Vp8LBitWriter writer, bool header, bool smallest)
    {
        if (!smallest)
        {
            EncodeAbove(image, writer, header);
            return;
        }

        if (image.Width * image.Height >= SmallImagePixels)
        {
            EncodeBlocks(image, writer, header);
            return;
        }

        using var blocks = new Vp8LBitWriter(image.ByteLength / 2);
        EncodeBlocks(image, blocks, header);
        blocks.Flush();
        using var above = new Vp8LBitWriter(image.ByteLength / 2);
        EncodeAbove(image, above, header);
        above.Flush();
        writer.WriteBytes(blocks.Written.Length <= above.Written.Length ? blocks.Written : above.Written);
    }

    /// <summary>Below this many pixels an image of few colours is written both ways, and the shorter kept.</summary>
    private const int SmallImagePixels = 65536;

    /// <summary>The predictor's blocks are 2^4 = 16 pixels square.</summary>
    private const int PredictorBits = 4;

    /// <summary>The colour cache, when it pays, holds 2^10 colours.</summary>
    private const int CacheBits = 10;

    /// <summary>
    ///     At most 256 colours: the colour-indexing transform alone, its table delta-coded, and the indices
    ///     packed and prefix-coded with runs.
    /// </summary>
    private static void EncodeIndexed(PixelBuffer image, ReadOnlySpan<uint> palette, Vp8LBitWriter writer, bool header)
    {
        var width = image.Width;
        var height = image.Height;
        var bits = Vp8LPalette.PackingBits(palette.Length);
        var packedWidth = Vp8LInverseTransforms.DivideRoundingUp(width, bits);
        var packed = ArrayPool<uint>.Shared.Rent(packedWidth * height);
        try
        {
            var opaque = true;
            foreach (var colour in palette)
                opaque &= colour >> 24 == 0xFF;
            if (header)
                WriteHeader(writer, width, height, opaque);

            writer.Write(1, 1);
            writer.Write(3, 2);
            writer.Write((uint)palette.Length - 1, 8);
            Span<uint> deltas = stackalloc uint[palette.Length];
            deltas[0] = palette[0];
            for (var i = 1; i < palette.Length; i++)
                deltas[i] = Vp8LInverseTransforms.Subtract(palette[i], palette[i - 1]);
            writer.Write(0, 1); // the table has no colour cache
            Vp8LImageWriter.Write(writer, deltas);
            writer.Write(0, 1); // no more transforms

            var indices = packed.AsSpan(0, packedWidth * height);
            Vp8LPalette.Bundle(image.Pixels, width, height, palette, bits, indices);
            writer.Write(0, 1); // no colour cache
            writer.Write(0, 1); // one group of codes
            Vp8LImageWriter.Write(writer, indices);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(packed);
        }
    }

    private static void WriteHeader(Vp8LBitWriter writer, int width, int height, bool opaque)
    {
        writer.Write(0x2F, 8);
        writer.Write((uint)width - 1, 14);
        writer.Write((uint)height - 1, 14);
        writer.Write(opaque ? 0u : 1u, 1);
        writer.Write(0, 3);
    }

    /// <summary>The fast way: subtract green and the predictor, all of mode 2, then the residues prefix-coded with runs.</summary>
    private static void EncodeAbove(PixelBuffer image, Vp8LBitWriter writer, bool header)
    {
        var width = image.Width;
        var height = image.Height;
        var count = width * height;
        var argb = ArrayPool<uint>.Shared.Rent(count);
        try
        {
            var pixels = argb.AsSpan(0, count);
            var opaque = ToGreenSubtracted(image.Pixels, pixels);
            if (header)
                WriteHeader(writer, width, height, opaque);
            ToAboveResidues(pixels, width, height);

            // Subtract green (type 2), then the predictor (type 0) with one block for the whole image
            // at the largest size, 512, all of mode 2: the pixel above.
            writer.Write(1, 1);
            writer.Write(2, 2);
            writer.Write(1, 1);
            writer.Write(0, 2);
            writer.Write(9 - 2, 3);
            writer.Write(0, 1); // the mode image has no colour cache
            Vp8LImageWriter.WriteSingle(writer, 2);
            for (var i = 0; i < 4; i++)
                Vp8LImageWriter.WriteSingle(writer, 0);
            writer.Write(0, 1); // no more transforms

            writer.Write(0, 1); // no colour cache
            writer.Write(0, 1); // one group of codes
            Vp8LImageWriter.Write(writer, pixels);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(argb);
        }
    }

    /// <summary>
    ///     Each pixel minus the one above, the first row minus the one to the left, the first pixel minus opaque black. Bottom-up, so
    ///     each row still has the row above as it was.
    /// </summary>
    private static void ToAboveResidues(Span<uint> pixels, int width, int height)
    {
        for (var y = height - 1; y > 0; y--)
        {
            var row = pixels.Slice(y * width, width);
            var above = pixels.Slice((y - 1) * width, width);
            var i = 0;
            for (; i + Vector<uint>.Count <= row.Length; i += Vector<uint>.Count)
                Vector.AsVectorUInt32(Vector.AsVectorByte(new Vector<uint>(row[i..])) - Vector.AsVectorByte(new Vector<uint>(above[i..]))).CopyTo(row[i..]);
            for (; i < row.Length; i++)
                row[i] = Vp8LInverseTransforms.Subtract(row[i], above[i]);
        }

        for (var x = width - 1; x > 0; x--)
            pixels[x] = Vp8LInverseTransforms.Subtract(pixels[x], pixels[x - 1]);
        pixels[0] = Vp8LInverseTransforms.Subtract(pixels[0], 0xFF000000);
    }

    /// <summary>
    ///     The smallest size: subtract green, then the predictor with each block of the mode its residues are smallest in, then the
    ///     residues prefix-coded with runs and, where it pays, a colour cache.
    /// </summary>
    private static void EncodeBlocks(PixelBuffer image, Vp8LBitWriter writer, bool header)
    {
        var width = image.Width;
        var height = image.Height;
        var count = width * height;
        var blocksPerRow = Vp8LInverseTransforms.DivideRoundingUp(width, PredictorBits);
        var modeCount = blocksPerRow * Vp8LInverseTransforms.DivideRoundingUp(height, PredictorBits);
        var argb = ArrayPool<uint>.Shared.Rent(count);
        var residues = ArrayPool<uint>.Shared.Rent(count);
        var modes = ArrayPool<uint>.Shared.Rent(modeCount);
        try
        {
            var pixels = argb.AsSpan(0, count);
            var opaque = ToGreenSubtracted(image.Pixels, pixels);
            if (header)
                WriteHeader(writer, width, height, opaque);

            // Subtract green (type 2), then the predictor (type 0), each block of the mode its residues are smallest in.
            writer.Write(1, 1);
            writer.Write(2, 2);
            var output = residues.AsSpan(0, count);
            var blockModes = modes.AsSpan(0, modeCount);
            Vp8LForwardPredictor.Apply(pixels, output, width, height, PredictorBits, blockModes);
            writer.Write(1, 1);
            writer.Write(0, 2);
            writer.Write(PredictorBits - 2, 3);
            writer.Write(0, 1); // the mode image has no colour cache
            Vp8LImageWriter.Write(writer, blockModes);
            writer.Write(0, 1); // no more transforms

            Vp8LImageWriter.WriteMain(writer, output, CacheBits);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(argb);
            ArrayPool<uint>.Shared.Return(residues);
            ArrayPool<uint>.Shared.Return(modes);
        }
    }

    /// <summary>
    ///     RGBA to ARGB, green subtracted from red and blue. Returns whether every pixel is opaque. Per-channel subtraction modulo 256
    ///     is byte-wise subtraction.
    /// </summary>
    private static bool ToGreenSubtracted(ReadOnlySpan<byte> rgba, Span<uint> pixels)
    {
        var bytes = MemoryMarshal.AsBytes(pixels);
        rgba.CopyTo(bytes);
        var opaque = true;
        var i = 0;
        var count = Vector<uint>.Count;
        var low = new Vector<uint>(0xFF);
        var alphaMask = new Vector<uint>(0xFF000000);
        var opaqueSoFar = Vector<uint>.AllBitsSet;
        for (; i + count <= pixels.Length; i += count)
        {
            // R and B swap places (RGBA bytes to an ARGB word), then green comes off both.
            var v = new Vector<uint>(pixels[i..]);
            var red = v & low;
            var blue = Vector.ShiftRightLogical(v, 16) & low;
            v = (v & new Vector<uint>(0xFF00FF00)) | Vector.ShiftLeft(red, 16) | blue;
            var green = Vector.ShiftRightLogical(v, 8) & low;
            v = Vector.AsVectorUInt32(Vector.AsVectorByte(v) - Vector.AsVectorByte(Vector.ShiftLeft(green, 16) | green));
            opaqueSoFar &= Vector.Equals(v & alphaMask, alphaMask);
            v.CopyTo(pixels[i..]);
        }

        opaque = opaqueSoFar == Vector<uint>.AllBitsSet;
        for (; i < pixels.Length; i++)
        {
            var p = pixels[i];
            var argb = (p & 0xFF00FF00) | ((p & 0xFF) << 16) | ((p >> 16) & 0xFF);
            var green = (argb >> 8) & 0xFF;
            pixels[i] = Vp8LInverseTransforms.Subtract(argb, (green << 16) | green);
            opaque &= argb >> 24 == 0xFF;
        }

        return opaque;
    }
}
