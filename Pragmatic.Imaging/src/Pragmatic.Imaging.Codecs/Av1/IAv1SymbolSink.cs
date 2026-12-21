namespace Pragmatic.Imaging.Codecs.Av1;

/// <summary>
///     Where a block's symbols go: the range encoder, which writes them and adapts each CDF, or a rate count, which only
///     adds up what they would cost, so the same code chooses a block and then writes it.
/// </summary>
internal interface IAv1SymbolSink
{
    void Symbol(int symbol, Span<ushort> cdf);

    void Bit(int bit);

    void Golomb(uint value);
}
