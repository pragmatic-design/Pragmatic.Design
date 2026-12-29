namespace Pragmatic.Imaging.Codecs.Jpeg2000;

/// <summary>
///     The contexts of Tier-1 (T.800 D.3): zero coding (0 to 8, Table D.1), sign coding (9 to 13, Table D.3), magnitude
///     refinement (14 to 16, Table D.4), run-length (17) and uniform (18), with the state each starts in (Table D.7).
/// </summary>
internal static class Jpeg2000Contexts
{
    public const int Count = 19;
    public const int RunLength = 17;
    public const int Uniform = 18;

    // Zero coding by band group (LL and LH, HL, HH), horizontal (0 to 2), vertical (0 to 2) and diagonal (0 to 4) neighbours.
    private static readonly byte[] ZeroCoding = BuildZeroCoding();

    /// <summary>Every context at its initial state, in the byte form <see cref="Arithmetic.MqDecoder" /> keeps.</summary>
    public static void Reset(Span<byte> contexts)
    {
        contexts.Clear();
        contexts[0] = 4 << 1;
        contexts[RunLength] = 3 << 1;
        contexts[Uniform] = 46 << 1;
    }

    /// <summary>The group a band's zero coding reads: 0 for LL and LH, 1 for HL (its neighbours transposed), 2 for HH.</summary>
    public static int Group(Jpeg2000BandKind kind) => kind switch
    {
        Jpeg2000BandKind.HL => 1,
        Jpeg2000BandKind.HH => 2,
        _ => 0,
    };

    public static int Zero(int group, int horizontal, int vertical, int diagonal) =>
        ZeroCoding[group * 45 + horizontal * 15 + vertical * 5 + diagonal];

    /// <summary>
    ///     The zero coding context of each group for each 3 x 3 window of significance around a coefficient, as
    ///     <see cref="Jpeg2000BlockDecoder" /> reads it from a stripe column: bit 3 * row + column, row and column 0 to 2,
    ///     the coefficient itself at bit 4 and ignored. 512 a group.
    /// </summary>
    public static readonly byte[] ZeroByWindow = BuildZeroByWindow();

    /// <summary>
    ///     The sign context of each set of neighbours: significance of west, east, north and south in the low four bits, their
    ///     signs (1 negative) in the high four; the context in the low bits of the entry, the bit to XOR with in bit 7.
    /// </summary>
    public static readonly byte[] SignByNeighbours = BuildSignByNeighbours();

    private static byte[] BuildZeroByWindow()
    {
        var table = new byte[3 * 512];
        for (var group = 0; group < 3; group++)
        {
            for (var window = 0; window < 512; window++)
            {
                int Bit(int position) => (window >> position) & 1;
                int h = Bit(3) + Bit(5), v = Bit(1) + Bit(7), d = Bit(0) + Bit(2) + Bit(6) + Bit(8);
                table[group * 512 + window] = (byte)Zero(group, h, v, d);
            }
        }

        return table;
    }

    private static byte[] BuildSignByNeighbours()
    {
        var table = new byte[256];
        for (var bits = 0; bits < 256; bits++)
        {
            int Contribution(int side) => ((bits >> side) & 1) == 0 ? 0 : ((bits >> (side + 4)) & 1) != 0 ? -1 : 1;
            var (context, xor) = Sign(Math.Clamp(Contribution(0) + Contribution(1), -1, 1), Math.Clamp(Contribution(2) + Contribution(3), -1, 1));
            table[bits] = (byte)(context | (xor << 7));
        }

        return table;
    }

    /// <summary>
    ///     The sign context and the bit its decoded symbol is XORed with (Table D.3), from the horizontal and vertical
    ///     contributions, each -1, 0 or 1.
    /// </summary>
    public static (int Context, int Xor) Sign(int horizontal, int vertical)
    {
        if (horizontal == 0)
            return vertical == 0 ? (9, 0) : (10, vertical < 0 ? 1 : 0);
        var xor = horizontal < 0 ? 1 : 0;
        var v = horizontal < 0 ? -vertical : vertical;
        return (v > 0 ? 13 : v == 0 ? 12 : 11, xor);
    }

    private static byte[] BuildZeroCoding()
    {
        var table = new byte[3 * 45];
        for (var h = 0; h < 3; h++)
        {
            for (var v = 0; v < 3; v++)
            {
                for (var d = 0; d < 5; d++)
                {
                    table[h * 15 + v * 5 + d] = LowPass(h, v, d);
                    table[45 + h * 15 + v * 5 + d] = LowPass(v, h, d);
                    table[90 + h * 15 + v * 5 + d] = Diagonal(h + v, d);
                }
            }
        }

        return table;
    }

    private static byte LowPass(int h, int v, int d) => (h, v, d) switch
    {
        (2, _, _) => 8,
        (1, >= 1, _) => 7,
        (1, 0, >= 1) => 6,
        (1, 0, 0) => 5,
        (0, 2, _) => 4,
        (0, 1, _) => 3,
        (0, 0, >= 2) => 2,
        (0, 0, 1) => 1,
        _ => 0,
    };

    private static byte Diagonal(int hv, int d) => (hv, d) switch
    {
        (_, >= 3) => 8,
        (>= 1, 2) => 7,
        (0, 2) => 6,
        (>= 2, 1) => 5,
        (1, 1) => 4,
        (0, 1) => 3,
        (>= 2, 0) => 2,
        (1, 0) => 1,
        _ => 0,
    };
}
