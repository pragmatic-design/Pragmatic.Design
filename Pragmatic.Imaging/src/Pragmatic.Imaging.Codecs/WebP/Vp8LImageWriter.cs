using System.Buffers;
using System.Numerics;

namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     Writes one entropy-coded image of the lossless format (RFC 9649, section 5.2.2) with one group of codes: the five prefix codes,
///     then each pixel as a literal or, when the colour cache holds it, its key; a run of a repeated pixel as a backward reference of
///     distance 1. The colour cache line and the group bit before the codes are the caller's, since a sub-image has no group bit.
/// </summary>
internal static class Vp8LImageWriter
{
    private const int LiteralCodes = 256;
    private const int LengthCodes = 24;
    private const int MaxRun = 4096;

    /// <summary>The distance symbol of the pixel to the left: distance code 2, (1, 0) in the format's table of neighbours.</summary>
    private const int LeftDistanceSymbol = 1;

    /// <summary>The colour cache's hash multiplier (RFC 9649, section 5.2.3).</summary>
    private const uint CacheMultiplier = 0x1E35A7BD;

    /// <summary>
    ///     Writes the main image of a stream: whether it has a colour cache, of 2^<paramref name="cacheBits" /> colours or none,
    ///     whichever its estimated cost is lower with, then its one group of codes and its pixels.
    /// </summary>
    /// <remarks>
    ///     A cache turns a colour seen recently into one symbol, and costs a code for the green alphabet a thousand symbols longer: a
    ///     photograph gains, a small or flat image loses (a gradient of 170 bytes became 382 with one).
    /// </remarks>
    public static void WriteMain(Vp8LBitWriter writer, ReadOnlySpan<uint> pixels, int cacheBits)
    {
        var chosen = EstimateBits(pixels, cacheBits) < EstimateBits(pixels, 0) ? cacheBits : 0;
        if (chosen == 0)
        {
            writer.Write(0, 1);
        }
        else
        {
            writer.Write(1, 1);
            writer.Write((uint)chosen, 4);
        }

        writer.Write(0, 1); // one group of codes
        Write(writer, pixels, chosen);
    }

    /// <summary>
    ///     What the pixels cost with a colour cache of 2^<paramref name="cacheBits" /> colours, or none for 0: the Shannon entropy of
    ///     each alphabet, and a few bits for each symbol its code has to list.
    /// </summary>
    private static double EstimateBits(ReadOnlySpan<uint> pixels, int cacheBits)
    {
        var cacheSize = cacheBits == 0 ? 0 : 1 << cacheBits;
        var greenSize = LiteralCodes + LengthCodes + cacheSize;
        var total = greenSize + 3 * LiteralCodes;
        var frequencies = ArrayPool<uint>.Shared.Rent(total);
        var cache = ArrayPool<uint>.Shared.Rent(Math.Max(cacheSize, 1));
        try
        {
            frequencies.AsSpan(0, total).Clear();
            var colours = cache.AsSpan(0, cacheSize);
            colours.Clear();
            Count(pixels, colours, cacheBits, frequencies.AsSpan(0, greenSize), frequencies.AsSpan(greenSize, LiteralCodes),
                frequencies.AsSpan(greenSize + LiteralCodes, LiteralCodes), frequencies.AsSpan(greenSize + 2 * LiteralCodes, LiteralCodes));
            return Cost(frequencies.AsSpan(0, greenSize)) + Cost(frequencies.AsSpan(greenSize, LiteralCodes)) +
                   Cost(frequencies.AsSpan(greenSize + LiteralCodes, LiteralCodes)) + Cost(frequencies.AsSpan(greenSize + 2 * LiteralCodes, LiteralCodes));
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(frequencies);
            ArrayPool<uint>.Shared.Return(cache);
        }
    }

    /// <summary>The bits to code <paramref name="frequencies" /> at their entropy, and about four to list each symbol used.</summary>
    private static double Cost(ReadOnlySpan<uint> frequencies)
    {
        const double ListedSymbolBits = 4;
        uint sum = 0;
        double bits = 0;
        var used = 0;
        foreach (var frequency in frequencies)
        {
            if (frequency == 0)
                continue;
            sum += frequency;
            bits -= Vp8LEntropy.SLog2(frequency);
            used++;
        }

        return bits + Vp8LEntropy.SLog2(sum) + used * ListedSymbolBits;
    }

    /// <summary>
    ///     Writes the codes and the pixels of <paramref name="pixels" />, with a colour cache of 2^<paramref name="cacheBits" />
    ///     colours, or none for 0.
    /// </summary>
    public static void Write(Vp8LBitWriter writer, ReadOnlySpan<uint> pixels, int cacheBits = 0)
    {
        var cacheSize = cacheBits == 0 ? 0 : 1 << cacheBits;
        var greenSize = LiteralCodes + LengthCodes + cacheSize;
        var total = greenSize + 3 * LiteralCodes;
        var frequencies = ArrayPool<uint>.Shared.Rent(total);
        var lengths = ArrayPool<byte>.Shared.Rent(total);
        var codes = ArrayPool<ushort>.Shared.Rent(total);
        var cache = ArrayPool<uint>.Shared.Rent(Math.Max(cacheSize, 1));
        try
        {
            var greenFrequencies = frequencies.AsSpan(0, greenSize);
            var redFrequencies = frequencies.AsSpan(greenSize, LiteralCodes);
            var blueFrequencies = frequencies.AsSpan(greenSize + LiteralCodes, LiteralCodes);
            var alphaFrequencies = frequencies.AsSpan(greenSize + 2 * LiteralCodes, LiteralCodes);
            frequencies.AsSpan(0, total).Clear();
            var colours = cache.AsSpan(0, cacheSize);
            colours.Clear();
            Count(pixels, colours, cacheBits, greenFrequencies, redFrequencies, blueFrequencies, alphaFrequencies);

            var green = new Code(lengths.AsSpan(0, greenSize), codes.AsSpan(0, greenSize));
            var red = new Code(lengths.AsSpan(greenSize, LiteralCodes), codes.AsSpan(greenSize, LiteralCodes));
            var blue = new Code(lengths.AsSpan(greenSize + LiteralCodes, LiteralCodes), codes.AsSpan(greenSize + LiteralCodes, LiteralCodes));
            var alpha = new Code(lengths.AsSpan(greenSize + 2 * LiteralCodes, LiteralCodes), codes.AsSpan(greenSize + 2 * LiteralCodes, LiteralCodes));
            Vp8LCodeWriter.Write(writer, greenFrequencies, green.Lengths, green.Codes);
            Vp8LCodeWriter.Write(writer, redFrequencies, red.Lengths, red.Codes);
            Vp8LCodeWriter.Write(writer, blueFrequencies, blue.Lengths, blue.Codes);
            Vp8LCodeWriter.Write(writer, alphaFrequencies, alpha.Lengths, alpha.Codes);
            WriteSingle(writer, LeftDistanceSymbol);

            colours.Clear();
            Emit(writer, pixels, colours, cacheBits, green, red, blue, alpha);
        }
        finally
        {
            ArrayPool<uint>.Shared.Return(frequencies);
            ArrayPool<byte>.Shared.Return(lengths);
            ArrayPool<ushort>.Shared.Return(codes);
            ArrayPool<uint>.Shared.Return(cache);
        }
    }

    /// <summary>A simple code with one symbol, which takes no bits to read.</summary>
    public static void WriteSingle(Vp8LBitWriter writer, int symbol)
    {
        writer.Write(1, 1);
        writer.Write(0, 1);
        if (symbol <= 1)
        {
            writer.Write(0, 1);
            writer.Write((uint)symbol, 1);
        }
        else
        {
            writer.Write(1, 1);
            writer.Write((uint)symbol, 8);
        }
    }

    private static void Count(ReadOnlySpan<uint> pixels, Span<uint> cache, int cacheBits, Span<uint> green, Span<uint> red, Span<uint> blue, Span<uint> alpha)
    {
        var shift = 32 - cacheBits;
        var i = 0;
        while (i < pixels.Length)
        {
            var p = pixels[i++];
            if (cacheBits > 0)
            {
                var key = (int)((CacheMultiplier * p) >> shift);
                if (cache[key] == p)
                {
                    green[LiteralCodes + LengthCodes + key]++;
                }
                else
                {
                    cache[key] = p;
                    CountLiteral(p, green, red, blue, alpha);
                }
            }
            else
            {
                CountLiteral(p, green, red, blue, alpha);
            }

            var run = i < pixels.Length && pixels[i] == p ? Run(pixels, i, p) : 0;
            if (run > 0)
            {
                green[LiteralCodes + Prefix(run, out _, out _)]++;
                i += run;
            }
        }
    }

    private static void CountLiteral(uint p, Span<uint> green, Span<uint> red, Span<uint> blue, Span<uint> alpha)
    {
        green[(int)(p >> 8) & 0xFF]++;
        red[(int)(p >> 16) & 0xFF]++;
        blue[(int)p & 0xFF]++;
        alpha[(int)(p >> 24)]++;
    }

    private static void Emit(Vp8LBitWriter writer, ReadOnlySpan<uint> pixels, Span<uint> cache, int cacheBits, Code green, Code red, Code blue, Code alpha)
    {
        // Each literal symbol's code and length in one word (length above bit 16): one load per channel.
        Span<uint> greenTable = stackalloc uint[LiteralCodes];
        Span<uint> redTable = stackalloc uint[LiteralCodes];
        Span<uint> blueTable = stackalloc uint[LiteralCodes];
        Span<uint> alphaTable = stackalloc uint[LiteralCodes];
        for (var s = 0; s < LiteralCodes; s++)
        {
            greenTable[s] = green.Codes[s] | ((uint)green.Lengths[s] << 16);
            redTable[s] = red.Codes[s] | ((uint)red.Lengths[s] << 16);
            blueTable[s] = blue.Codes[s] | ((uint)blue.Lengths[s] << 16);
            alphaTable[s] = alpha.Codes[s] | ((uint)alpha.Lengths[s] << 16);
        }

        var shift = 32 - cacheBits;
        var i = 0;
        while (i < pixels.Length)
        {
            var p = pixels[i++];
            var literal = true;
            if (cacheBits > 0)
            {
                var key = (int)((CacheMultiplier * p) >> shift);
                if (cache[key] == p)
                {
                    var symbol = LiteralCodes + LengthCodes + key;
                    writer.Write(green.Codes[symbol], green.Lengths[symbol]);
                    literal = false;
                }
                else
                {
                    cache[key] = p;
                }
            }

            if (literal)
            {
                var g = greenTable[(int)(p >> 8) & 0xFF];
                var r = redTable[(int)(p >> 16) & 0xFF];
                var b = blueTable[(int)p & 0xFF];
                var a = alphaTable[(int)(p >> 24)];
                var greenLength = (int)(g >> 16);
                var blueLength = (int)(b >> 16);
                writer.Write((g & 0xFFFF) | ((r & 0xFFFF) << greenLength), greenLength + (int)(r >> 16));
                writer.Write((b & 0xFFFF) | ((a & 0xFFFF) << blueLength), blueLength + (int)(a >> 16));
            }

            var run = i < pixels.Length && pixels[i] == p ? Run(pixels, i, p) : 0;
            if (run > 0)
            {
                var symbol = LiteralCodes + Prefix(run, out var extraBits, out var extra);
                writer.Write(green.Codes[symbol], green.Lengths[symbol]);
                writer.Write((uint)extra, extraBits);
                i += run;
            }
        }
    }

    /// <summary>How many pixels from <paramref name="start" /> repeat <paramref name="pixel" />, up to the longest run the format codes.</summary>
    private static int Run(ReadOnlySpan<uint> pixels, int start, uint pixel)
    {
        var end = Math.Min(pixels.Length, start + MaxRun);
        var i = start;
        while (i < end && pixels[i] == pixel)
            i++;
        return i - start;
    }

    /// <summary>The prefix symbol of a length or distance, with its extra bits (RFC 9649, section 5.2.2).</summary>
    private static int Prefix(int value, out int extraBits, out int extra)
    {
        var d = value - 1;
        if (d < 2)
        {
            extraBits = 0;
            extra = 0;
            return d;
        }

        var highest = BitOperations.Log2((uint)d);
        var second = (d >> (highest - 1)) & 1;
        extraBits = highest - 1;
        extra = d & ((1 << extraBits) - 1);
        return 2 * highest + second;
    }

    private readonly ref struct Code(Span<byte> lengths, Span<ushort> codes)
    {
        public Span<byte> Lengths { get; } = lengths;

        public Span<ushort> Codes { get; } = codes;
    }
}
