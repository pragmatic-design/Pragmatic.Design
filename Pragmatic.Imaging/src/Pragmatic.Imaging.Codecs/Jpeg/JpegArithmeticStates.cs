namespace Pragmatic.Imaging.Codecs.Jpeg;

/// <summary>
///     The probability estimation of the arithmetic decoder: ITU T.81 Table D.2, one entry per state, Qe in the top 16 bits, the
///     next state after a more probable symbol in the next 8, then whether a less probable one switches the sense (bit 7) and the
///     next state after it (bits 0 to 6). The last entry, 113, is not in the table: a fixed estimate of one half, whose next state
///     is itself, for the bins T.81 codes without adapting (the sign of an AC coefficient, a refinement bit).
/// </summary>
internal static class JpegArithmeticStates
{
    public const byte FixedHalf = 113;

    public static ReadOnlySpan<int> Table => Entries;

    // Built once: a span over computed values would be a new array on every read.
    private static readonly int[] Entries =
    [
        State(0x5a1d, 1, 1, 1), State(0x2586, 14, 2, 0), State(0x1114, 16, 3, 0), State(0x080b, 18, 4, 0),
        State(0x03d8, 20, 5, 0), State(0x01da, 23, 6, 0), State(0x00e5, 25, 7, 0), State(0x006f, 28, 8, 0),
        State(0x0036, 30, 9, 0), State(0x001a, 33, 10, 0), State(0x000d, 35, 11, 0), State(0x0006, 9, 12, 0),
        State(0x0003, 10, 13, 0), State(0x0001, 12, 13, 0), State(0x5a7f, 15, 15, 1), State(0x3f25, 36, 16, 0),
        State(0x2cf2, 38, 17, 0), State(0x207c, 39, 18, 0), State(0x17b9, 40, 19, 0), State(0x1182, 42, 20, 0),
        State(0x0cef, 43, 21, 0), State(0x09a1, 45, 22, 0), State(0x072f, 46, 23, 0), State(0x055c, 48, 24, 0),
        State(0x0406, 49, 25, 0), State(0x0303, 51, 26, 0), State(0x0240, 52, 27, 0), State(0x01b1, 54, 28, 0),
        State(0x0144, 56, 29, 0), State(0x00f5, 57, 30, 0), State(0x00b7, 59, 31, 0), State(0x008a, 60, 32, 0),
        State(0x0068, 62, 33, 0), State(0x004e, 63, 34, 0), State(0x003b, 32, 35, 0), State(0x002c, 33, 9, 0),
        State(0x5ae1, 37, 37, 1), State(0x484c, 64, 38, 0), State(0x3a0d, 65, 39, 0), State(0x2ef1, 67, 40, 0),
        State(0x261f, 68, 41, 0), State(0x1f33, 69, 42, 0), State(0x19a8, 70, 43, 0), State(0x1518, 72, 44, 0),
        State(0x1177, 73, 45, 0), State(0x0e74, 74, 46, 0), State(0x0bfb, 75, 47, 0), State(0x09f8, 77, 48, 0),
        State(0x0861, 78, 49, 0), State(0x0706, 79, 50, 0), State(0x05cd, 48, 51, 0), State(0x04de, 50, 52, 0),
        State(0x040f, 50, 53, 0), State(0x0363, 51, 54, 0), State(0x02d4, 52, 55, 0), State(0x025c, 53, 56, 0),
        State(0x01f8, 54, 57, 0), State(0x01a4, 55, 58, 0), State(0x0160, 56, 59, 0), State(0x0125, 57, 60, 0),
        State(0x00f6, 58, 61, 0), State(0x00cb, 59, 62, 0), State(0x00ab, 61, 63, 0), State(0x008f, 61, 32, 0),
        State(0x5b12, 65, 65, 1), State(0x4d04, 80, 66, 0), State(0x412c, 81, 67, 0), State(0x37d8, 82, 68, 0),
        State(0x2fe8, 83, 69, 0), State(0x293c, 84, 70, 0), State(0x2379, 86, 71, 0), State(0x1edf, 87, 72, 0),
        State(0x1aa9, 87, 73, 0), State(0x174e, 72, 74, 0), State(0x1424, 72, 75, 0), State(0x119c, 74, 76, 0),
        State(0x0f6b, 74, 77, 0), State(0x0d51, 75, 78, 0), State(0x0bb6, 77, 79, 0), State(0x0a40, 77, 48, 0),
        State(0x5832, 80, 81, 1), State(0x4d1c, 88, 82, 0), State(0x438e, 89, 83, 0), State(0x3bdd, 90, 84, 0),
        State(0x34ee, 91, 85, 0), State(0x2eae, 92, 86, 0), State(0x299a, 93, 87, 0), State(0x2516, 86, 71, 0),
        State(0x5570, 88, 89, 1), State(0x4ca9, 95, 90, 0), State(0x44d9, 96, 91, 0), State(0x3e22, 97, 92, 0),
        State(0x3824, 99, 93, 0), State(0x32b4, 99, 94, 0), State(0x2e17, 93, 86, 0), State(0x56a8, 95, 96, 1),
        State(0x4f46, 101, 97, 0), State(0x47e5, 102, 98, 0), State(0x41cf, 103, 99, 0), State(0x3c3d, 104, 100, 0),
        State(0x375e, 99, 93, 0), State(0x5231, 105, 102, 0), State(0x4c0f, 106, 103, 0), State(0x4639, 107, 104, 0),
        State(0x415e, 103, 99, 0), State(0x5627, 105, 106, 1), State(0x50e7, 108, 107, 0), State(0x4b85, 109, 103, 0),
        State(0x5597, 110, 109, 0), State(0x504f, 111, 107, 0), State(0x5a10, 110, 111, 1), State(0x5522, 112, 109, 0),
        State(0x59eb, 112, 111, 1),
        State(0x5a1d, FixedHalf, FixedHalf, 0),
    ];

    // Qe, the next state after a less probable symbol, after a more probable one, and whether the first switches the sense.
    private static int State(int qe, int nextLps, int nextMps, int switchMps) => (qe << 16) | (nextMps << 8) | (switchMps << 7) | nextLps;
}
