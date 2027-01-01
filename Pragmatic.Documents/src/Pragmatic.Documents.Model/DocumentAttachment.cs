namespace Pragmatic.Documents.Model;

/// <summary>
///     A file that belongs to the document, such as the XML of a Factur-X invoice. The PDF renderer embeds it; the DOCX
///     renderer, which has nowhere to put it, refuses the document unless told to leave attachments out.
/// </summary>
public sealed record DocumentAttachment
{
    /// <summary>The name the file is listed under, and the name a viewer saves it as.</summary>
    public required string FileName { get; init; }

    /// <summary>The file's bytes; base64 in the JSON form.</summary>
    public required byte[] Content { get; init; }

    /// <summary>The MIME type. Default: <c>application/octet-stream</c>.</summary>
    public string MimeType { get; init; } = "application/octet-stream";

    /// <summary>A description a viewer shows beside the name; null for none.</summary>
    public string? Description { get; init; }

    /// <summary>How the file relates to the document. PDF/A-3 asks for one on every file.</summary>
    public AttachmentRelationship Relationship { get; init; } = AttachmentRelationship.Unspecified;

    /// <summary>The file's modification date; when null, the moment the document is rendered.</summary>
    public DateTimeOffset? Modified { get; init; }
}
