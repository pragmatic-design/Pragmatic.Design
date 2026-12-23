namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Where a block's symbols go: the record of the tile, which keeps them to be written once the loop filters are chosen
///     and adapts each CDF, or a rate count, which only adds up what they would cost, so the same code chooses a block and
///     then writes it.
/// </summary>
internal interface IAv1SymbolSink
{
    void Symbol(int symbol, Span<ushort> cdf);

    void Bit(int bit);

    void Golomb(uint value);

    /// <summary>A block that codes coefficients has reached the place of <c>read_cdef</c>.</summary>
    void CdefPoint();
}
