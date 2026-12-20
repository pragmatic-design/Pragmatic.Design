// Follows libwebp (BSD-3-Clause, Copyright (c) 2010 Google Inc.): see THIRD-PARTY-NOTICES.md.
using System.Runtime.CompilerServices;

namespace Pragmatic.Imaging.Codecs.WebP;

/// <summary>
///     The cost in bits of coding symbols, as the lossless encoder estimates it to choose between transforms: <c>n log2 n</c> from a
///     table for the small counts a block holds, and the combined Shannon entropy of libwebp's <c>CombinedShannonEntropy</c>.
/// </summary>
internal static class Vp8LEntropy
{
    private const int TableSize = 4096;

    private static readonly float[] NLog2N = BuildTable();

    /// <summary><c>n log2 n</c>, 0 for 0.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SLog2(uint n) => n < TableSize ? NLog2N[n] : n * MathF.Log2(n);

    private static float[] BuildTable()
    {
        var table = new float[TableSize];
        for (var n = 1; n < TableSize; n++)
            table[n] = (float)(n * Math.Log2(n));
        return table;
    }
}
