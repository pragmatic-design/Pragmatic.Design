namespace Pragmatic.Pdf;

/// <summary>
///     An annotation found on a page, of any kind: a note, a link, a form field's widget, one a viewer drew. Read by
///     <see cref="PdfDocument.ReadAnnotations" />.
/// </summary>
public sealed record PdfAnnotationInfo
{
    /// <summary>The page it is on, from 1.</summary>
    public required int Page { get; init; }

    /// <summary>Its subtype as the file names it: <c>Text</c> for a note, <c>Link</c>, <c>Highlight</c>, <c>Square</c>, <c>Widget</c>, and so on.</summary>
    public required string Subtype { get; init; }

    /// <summary>Where it is, in the page's own points.</summary>
    public required PdfRectangle Bounds { get; init; }

    /// <summary>Its text or comment; null when it has none.</summary>
    public string? Contents { get; init; }

    /// <summary>Who made it; null when the file does not say.</summary>
    public string? Author { get; init; }

    /// <summary>The web address a link goes to; null for anything else.</summary>
    public Uri? Uri { get; init; }

    /// <summary>The page of this document a link goes to, from 1; null for anything else.</summary>
    public int? TargetPage { get; init; }
}
