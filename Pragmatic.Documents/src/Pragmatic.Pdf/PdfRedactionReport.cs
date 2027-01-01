namespace Pragmatic.Pdf;

/// <summary>What <see cref="PdfDocument.ApplyRedactions" /> removed, once the result was read back and found clean.</summary>
public sealed record PdfRedactionReport
{
    /// <summary>The areas applied, the marks of every page.</summary>
    public required int Areas { get; init; }

    /// <summary>Glyphs removed from the text shown, in pages and in forms.</summary>
    public required int Glyphs { get; init; }

    /// <summary>Images whose pixels under an area were overwritten, inline images included.</summary>
    public required int ImagesRedacted { get; init; }

    /// <summary>Images under an area removed whole, as their samples could not be decoded to be overwritten.</summary>
    public required int ImagesRemoved { get; init; }

    /// <summary>Subpaths removed, each lying wholly inside an area; those crossing an area's edge are clipped there instead.</summary>
    public required int Subpaths { get; init; }

    /// <summary>Form XObjects written again with their content redacted, one for each place they were drawn with a change.</summary>
    public required int Forms { get; init; }

    /// <summary>Annotations removed: those over an area, form fields' widgets included, and the redaction marks themselves.</summary>
    public required int Annotations { get; init; }

    /// <summary>Form fields removed with the last of their widgets, their values with them.</summary>
    public required int Fields { get; init; }
}
