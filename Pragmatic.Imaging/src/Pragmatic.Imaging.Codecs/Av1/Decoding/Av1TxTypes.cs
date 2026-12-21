// Follows libaom (BSD-2-Clause, Copyright (c) 2016, Alliance for Open Media): see THIRD-PARTY-NOTICES.md.
namespace Pragmatic.Imaging.Codecs.Av1.Decoding;

/// <summary>
///     libaom's <c>TX_TYPE</c> sets (<c>blockd.h</c>): which transform types a transform size may code, how a coded
///     symbol maps to a type, and each type's class.
/// </summary>
internal static class Av1TxTypes
{
    public const int DctDct = 0;
    public const int ClassTwoD = 0;
    public const int ClassHorizontal = 1;
    public const int ClassVertical = 2;

    /// <summary><c>av1_num_ext_tx_set</c>, per set type.</summary>
    public static ReadOnlySpan<byte> SetSize => [1, 2, 5, 7, 12, 16];

    /// <summary><c>av1_ext_tx_inv[set type][symbol]</c>.</summary>
    private static ReadOnlySpan<byte> Inverse =>
    [
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        9, 0, 3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        9, 0, 10, 11, 3, 1, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        9, 10, 11, 0, 1, 2, 4, 5, 3, 6, 7, 8, 0, 0, 0, 0,
        9, 10, 11, 12, 13, 14, 15, 0, 1, 2, 4, 5, 3, 6, 7, 8,
    ];

    /// <summary><c>av1_ext_tx_used[set type][tx type]</c>.</summary>
    private static ReadOnlySpan<byte> Used =>
    [
        1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        1, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
        1, 1, 1, 1, 0, 0, 0, 0, 0, 1, 1, 1, 0, 0, 0, 0,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
    ];

    /// <summary><c>ext_tx_set_index[is_inter][set type]</c>: the CDF set a set type reads with.</summary>
    private static ReadOnlySpan<sbyte> SetIndex => [0, -1, 2, 1, -1, -1, 0, 3, -1, -1, 2, 1];

    /// <summary><c>intra_mode_to_tx_type</c>: the transform an intra prediction mode implies.</summary>
    public static ReadOnlySpan<byte> FromIntraMode => [0, 1, 2, 0, 3, 1, 2, 2, 1, 3, 1, 2, 3];

    /// <summary><c>tx_type_to_class</c>.</summary>
    public static ReadOnlySpan<byte> Class => [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 2, 1, 2, 1, 2, 1];

    /// <summary><c>av1_get_ext_tx_set_type</c>.</summary>
    public static int SetType(int txSize, bool inter, bool reducedSet)
    {
        var squareUp = Av1TxSizes.SquareUp[txSize];
        if (squareUp > Av1TxSizes.Tx32X32)
            return 0;
        if (squareUp == Av1TxSizes.Tx32X32)
            return inter ? 1 : 0;
        if (reducedSet)
            return inter ? 1 : 2;
        var square16 = Av1TxSizes.Square[txSize] == Av1TxSizes.Tx16X16;
        return inter ? square16 ? 4 : 5 : square16 ? 2 : 3;
    }

    /// <summary><c>get_ext_tx_set</c>: the CDF set of <paramref name="setType" />.</summary>
    public static int CdfSet(int setType, bool inter) => SetIndex[(inter ? 6 : 0) + setType];

    public static int FromSymbol(int setType, int symbol) => Inverse[setType * 16 + symbol];

    public static bool IsUsed(int setType, int txType) => Used[setType * 16 + txType] != 0;
}
