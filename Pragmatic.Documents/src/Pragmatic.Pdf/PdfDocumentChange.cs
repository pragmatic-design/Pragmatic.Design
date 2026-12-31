namespace Pragmatic.Pdf;

/// <summary>
///     A change made to a document after a signature, found by comparing the revision the signature covers with the document as
///     it is, and whether the permissions in force allow it: the certification's level, and the fields the signature locks.
/// </summary>
public sealed record PdfDocumentChange
{
    /// <summary>What changed.</summary>
    public required PdfChangeKind Kind { get; init; }

    /// <summary>What it changed: a field's full name, <c>page 3</c>, an annotation's page, or the catalog entry.</summary>
    public required string Subject { get; init; }

    /// <summary>Whether the document's certification and the signature's field lock allow the change.</summary>
    public required bool Permitted { get; init; }
}
