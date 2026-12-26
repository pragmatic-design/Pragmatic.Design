namespace Pragmatic.Pdf;

/// <summary>
///     What a file says about itself: the document information dictionary, and the XMP packet of its catalog. Every entry is
///     null when the file does not have it.
/// </summary>
public sealed record PdfMetadata
{
    /// <summary>The title.</summary>
    public string? Title { get; init; }

    /// <summary>The person who wrote the document.</summary>
    public string? Author { get; init; }

    /// <summary>The subject.</summary>
    public string? Subject { get; init; }

    /// <summary>The keywords, as one string.</summary>
    public string? Keywords { get; init; }

    /// <summary>The application the document was written in, before it was turned into a PDF.</summary>
    public string? Creator { get; init; }

    /// <summary>The application that produced the PDF.</summary>
    public string? Producer { get; init; }

    /// <summary>When the document was created.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>When the document was last modified.</summary>
    public DateTimeOffset? Modified { get; init; }

    /// <summary>The XMP metadata packet of the catalog, as XML text.</summary>
    public string? Xmp { get; init; }
}
