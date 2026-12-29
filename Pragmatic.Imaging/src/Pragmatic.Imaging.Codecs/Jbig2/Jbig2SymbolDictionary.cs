namespace Pragmatic.Imaging.Codecs.Jbig2;

/// <summary>
///     A decoded symbol dictionary: the symbols it exports, for the text regions and dictionaries that refer to it, and,
///     if it retains them (7.4.2.2), the generic and refinement contexts its arithmetic coding ended in.
/// </summary>
internal sealed record Jbig2SymbolDictionary(IReadOnlyList<Jbig2Bitmap> Symbols, Jbig2SymbolDictionaryHeader Header,
    byte[]? GenericContexts, byte[]? RefinementContexts);
