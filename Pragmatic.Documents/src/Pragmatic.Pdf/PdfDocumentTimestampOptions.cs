namespace Pragmatic.Pdf;

/// <summary>How <see cref="PdfDocument.AddDocumentTimestamp(IPdfTimestampAuthority, PdfDocumentTimestampOptions?)" /> stamps a document.</summary>
public sealed record PdfDocumentTimestampOptions
{
    /// <summary>The new, invisible field the time-stamp fills; the first free of <c>DocumentTimestamp1</c>, <c>DocumentTimestamp2</c>… when null.</summary>
    public string? FieldName { get; init; }

    /// <summary>The bytes kept for the token. A token larger than this is refused rather than truncated.</summary>
    public int TimestampRoom { get; init; } = 8 * 1024;

    /// <summary>
    ///     Whether to ask the authority for one token first and keep that token's size, plus a margin, instead of
    ///     <see cref="TimestampRoom" />: one request more, and room for an authority whose tokens are large.
    /// </summary>
    public bool MeasureTimestampRoom { get; init; }
}
