namespace Pragmatic.Pdf;

/// <summary>A file embedded in a PDF: listed under its name, with its type, a description, its relationship to the document and its modification date.</summary>
public sealed record PdfAttachment
{
    /// <summary>The name the file is listed under, and the name a viewer saves it as. A second file of the same name replaces the first.</summary>
    public required string FileName { get; init; }

    /// <summary>The file's bytes.</summary>
    public required ReadOnlyMemory<byte> Content { get; init; }

    /// <summary>The MIME type, written as the embedded file's <c>/Subtype</c>. Default: <c>application/octet-stream</c>.</summary>
    public string MimeType { get; init; } = "application/octet-stream";

    /// <summary>A description a viewer shows beside the name; null for none.</summary>
    public string? Description { get; init; }

    /// <summary>How the file relates to the document. PDF/A-3 asks for one on every file.</summary>
    public PdfAttachmentRelationship Relationship { get; init; } = PdfAttachmentRelationship.Unspecified;

    /// <summary>The file's modification date; when null, the moment the file is embedded.</summary>
    public DateTimeOffset? Modified { get; init; }
}
