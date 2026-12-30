namespace Pragmatic.Pdf;

/// <summary>
///     One element of a file's structure tree: a heading, a paragraph, a table cell, a figure, a link. It owns pieces of the
///     page content, holds other elements, and may hold annotations.
/// </summary>
public sealed record PdfStructureElement
{
    /// <summary>Its structure type as the file writes it (<c>/S</c>), which may be one of the producer's own.</summary>
    public required string Type { get; init; }

    /// <summary>
    ///     Its standard structure type (ISO 32000-1 §14.8.4): <see cref="Type" /> followed through the file's role map, or
    ///     <see cref="Type" /> itself when the map does not name it.
    /// </summary>
    public required string StandardType { get; init; }

    /// <summary>Its title (<c>/T</c>); null when it has none.</summary>
    public string? Title { get; init; }

    /// <summary>Its alternative description (<c>/Alt</c>), what a screen reader says for a figure; null when it has none.</summary>
    public string? Alt { get; init; }

    /// <summary>The text that replaces its content when read (<c>/ActualText</c>), such as a word a hyphen split; null when it has none.</summary>
    public string? ActualText { get; init; }

    /// <summary>Its language (<c>/Lang</c>) where it differs from the document's; null when it states none.</summary>
    public string? Language { get; init; }

    /// <summary>Its identifier (<c>/ID</c>), which a note carries so a reference can name it; null when it has none.</summary>
    public string? Id { get; init; }

    /// <summary>The page its content is on, from 1, as the element states it (<c>/Pg</c>) or inherits it; null when neither says.</summary>
    public int? Page { get; init; }

    /// <summary>
    ///     The text of the content it owns and of its descendants' content, in the order the pages show it, set out as
    ///     <see cref="PdfDocument.ExtractText()" /> sets out a page: a space where pieces leave a gap, a line break where the
    ///     baseline moves, a line break between pages. Artifacts (running headers, page numbers) are in no element's text.
    /// </summary>
    public required string Text { get; init; }

    /// <summary>The elements it holds, in order.</summary>
    public required IReadOnlyList<PdfStructureElement> Children { get; init; }

    /// <summary>The pieces of page content it owns directly, in the order it lists them; its children's are theirs.</summary>
    public required IReadOnlyList<PdfMarkedContent> Content { get; init; }

    /// <summary>The annotations it holds directly (a link's annotation, a form field's widget), in the order it lists them.</summary>
    public required IReadOnlyList<PdfAnnotationInfo> Annotations { get; init; }
}
