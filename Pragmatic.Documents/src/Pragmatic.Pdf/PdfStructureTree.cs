namespace Pragmatic.Pdf;

/// <summary>
///     The logical structure of a tagged PDF (ISO 32000-1 §14.7): the elements a producer wrote over the page content, in
///     document order, as a screen reader follows them. Read by <see cref="PdfDocument.ReadStructure" />.
/// </summary>
public sealed record PdfStructureTree
{
    /// <summary>Whether the file declares itself tagged (<c>/MarkInfo /Marked true</c>).</summary>
    public required bool IsTagged { get; init; }

    /// <summary>The document's natural language (<c>/Lang</c> in the catalog), such as <c>en-GB</c>; null when the file states none.</summary>
    public string? Language { get; init; }

    /// <summary>The elements at the top of the tree, usually one <c>Document</c>; empty for a file with no structure tree.</summary>
    public required IReadOnlyList<PdfStructureElement> Elements { get; init; }
}
