namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A segment (T.88 7.2): its number, its type, the segments it refers to, and its data. <paramref name="Rows" /> is
///     the row count that ends the data of an immediate generic region whose length was not known (7.2.7), and is
///     already cut from <paramref name="Data" />.
/// </summary>
internal sealed record Jbig2Segment(uint Number, int Type, uint[] Referred, ReadOnlyMemory<byte> Data, uint? Rows = null)
{
    public const int SymbolDictionary = 0;
    public const int IntermediateText = 4;
    public const int ImmediateText = 6;
    public const int ImmediateLosslessText = 7;
    public const int PatternDictionary = 16;
    public const int IntermediateHalftone = 20;
    public const int ImmediateHalftone = 22;
    public const int ImmediateLosslessHalftone = 23;
    public const int IntermediateGeneric = 36;
    public const int ImmediateGeneric = 38;
    public const int ImmediateLosslessGeneric = 39;
    public const int IntermediateRefinement = 40;
    public const int ImmediateRefinement = 42;
    public const int ImmediateLosslessRefinement = 43;
    public const int PageInformation = 48;
    public const int EndOfPage = 49;
    public const int EndOfStripe = 50;
    public const int EndOfFile = 51;
    public const int Tables = 53;
}
