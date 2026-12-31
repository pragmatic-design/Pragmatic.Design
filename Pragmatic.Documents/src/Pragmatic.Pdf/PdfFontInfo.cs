namespace Pragmatic.Pdf;

/// <summary>
///     A font the document's pages use, with its embedded program when the file carries one. Read by
///     <see cref="PdfDocument.ReadFonts" />.
/// </summary>
public sealed record PdfFontInfo
{
    /// <summary>The first page that uses it, from 1. A font used on several pages is listed once.</summary>
    public required int Page { get; init; }

    /// <summary>
    ///     Its PostScript name (<c>/BaseFont</c>) without a subset tag; for a Type 3 font, which has none, its <c>/Name</c>
    ///     if it states one. Empty when the file names it nothing.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    ///     Whether the program is a subset, which the name says by a tag of six capital letters and a plus sign
    ///     (<c>ABCDEF+Helvetica</c>, §9.6.4): only the glyphs the document uses are embedded.
    /// </summary>
    public bool IsSubset { get; init; }

    /// <summary>The font type as the file names it: <c>Type1</c>, <c>MMType1</c>, <c>TrueType</c>, <c>Type3</c> or <c>Type0</c>.</summary>
    public required string Subtype { get; init; }

    /// <summary>For a <c>Type0</c> font, its descendant's type, <c>CIDFontType0</c> or <c>CIDFontType2</c>; null otherwise.</summary>
    public string? DescendantSubtype { get; init; }

    /// <summary>
    ///     The encoding as the file names it: a predefined encoding (<c>WinAnsiEncoding</c>) or CMap (<c>Identity-H</c>), the
    ///     base encoding of a <c>/Differences</c> dictionary, the <c>/CMapName</c> of an embedded CMap; null when it states
    ///     none and the font program decides.
    /// </summary>
    public string? Encoding { get; init; }

    /// <summary>Whether it carries a <c>/ToUnicode</c> CMap, the map from its codes to text.</summary>
    public bool HasToUnicode { get; init; }

    /// <summary>The format of the embedded program; null when the program is not embedded.</summary>
    public PdfFontProgramFormat? ProgramFormat { get; init; }

    /// <summary>The embedded program as a font file, its stream's filters undone; null when it is not embedded.</summary>
    public ReadOnlyMemory<byte>? Program { get; init; }

    /// <summary>Whether the program is embedded: a font that is not is drawn by a substitute the reader chooses.</summary>
    public bool IsEmbedded => Program is not null;
}
