using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     The bits a run of symbols would cost, in 1/256 bit, from the probabilities the CDFs hold now: an estimate, since it
///     neither adapts them nor counts the range coder's rounding.
/// </summary>
internal struct Av1RateCounter : IAv1SymbolSink
{
    /// <summary>One bit, in the unit of <see cref="Cost" />.</summary>
    public const int OneBit = 256;

    // -log2(p / 32768) in 1/256 bit, by p / 8.
    private static readonly ushort[] Costs = BuildCosts();

    public int Cost;

    public void Symbol(int symbol, Span<ushort> cdf) => Cost += Of(symbol, cdf);

    public void Bit(int bit) => Cost += OneBit;

    public void Golomb(uint value) => Cost += ((2 * (32 - BitOperations.LeadingZeroCount(value + 1))) - 1) * OneBit;

    // The CDEF index is chosen after the tile, and costs the same few bits whichever way a block is coded.
    public readonly void CdefPoint()
    {
    }

    /// <summary>The cost of <paramref name="symbol" /> in <paramref name="cdf" />, held as the range encoder holds it.</summary>
    public static int Of(int symbol, ReadOnlySpan<ushort> cdf)
    {
        var high = symbol > 0 ? cdf[symbol - 1] : 32768;
        var low = symbol < cdf.Length - 1 ? cdf[symbol] : 0;
        return Costs[Math.Max(high - low, 8) >> 3];
    }

    private static ushort[] BuildCosts()
    {
        var costs = new ushort[4097];
        for (var i = 1; i < costs.Length; i++)
            costs[i] = (ushort)Math.Round(-Math.Log2(i / 4096.0) * OneBit);
        costs[0] = costs[1];
        return costs;
    }
}
