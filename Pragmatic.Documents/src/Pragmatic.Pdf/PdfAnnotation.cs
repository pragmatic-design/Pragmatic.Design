namespace Pragmatic.Pdf;

/// <summary>
///     An annotation to add to a page: what kind, where, what it says or where it points. Viewers draw the kinds added from
///     their dictionaries, as the standard allows; no appearance stream is written.
/// </summary>
/// <example>
///     <code>
/// document.AddAnnotations([
///     new PdfAnnotation { Page = 1, Bounds = new PdfRectangle(72, 700, 92, 720), Contents = "Check this figure", Author = "Reviewer" },
///     new PdfAnnotation { Page = 2, Bounds = new PdfRectangle(72, 50, 200, 65), Kind = PdfAnnotationKind.Link, Uri = new Uri("https://example.com") },
/// ]);
///     </code>
/// </example>
public sealed record PdfAnnotation
{
    /// <summary>The page it goes on, from 1.</summary>
    public required int Page { get; init; }

    /// <summary>Where it goes, in the page's own points.</summary>
    public required PdfRectangle Bounds { get; init; }

    /// <summary>What kind of annotation it is.</summary>
    public PdfAnnotationKind Kind { get; init; } = PdfAnnotationKind.Note;

    /// <summary>The note's text, or the comment a highlight, rectangle or link carries.</summary>
    public string? Contents { get; init; }

    /// <summary>Who made it.</summary>
    public string? Author { get; init; }

    /// <summary>A link's web address. A link needs this or <see cref="TargetPage" />.</summary>
    public Uri? Uri { get; init; }

    /// <summary>The page of this document a link goes to, from 1. A link needs this or <see cref="Uri" />.</summary>
    public int? TargetPage { get; init; }

    /// <summary>The colour of the note's icon, the highlight or the rectangle's outline.</summary>
    public PdfColor Color { get; init; } = PdfColor.Yellow;

    /// <summary>Whether it is printed with the page, not only shown.</summary>
    public bool Print { get; init; } = true;
}
