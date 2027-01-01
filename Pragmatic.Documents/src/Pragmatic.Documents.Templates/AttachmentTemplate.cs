using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Templates;

/// <summary>
///     A file to attach to the document. Resolves to a <see cref="DocumentAttachment" />: its bytes come from the data at
///     <see cref="Source" /> (a <c>byte[]</c>, or a string written as UTF-8), or from the text in <see cref="Content" />.
/// </summary>
public sealed record AttachmentTemplate
{
    /// <summary>The attachment's file name — can contain <c>{{expressions}}</c>.</summary>
    public required string FileName { get; init; }

    public string MimeType { get; init; } = "application/octet-stream";

    /// <summary>The data path the bytes are read from. Exactly one of this and <see cref="Content" /> is set.</summary>
    public string? Source { get; init; }

    /// <summary>The attachment's content as text, written as UTF-8 — can contain <c>{{expressions}}</c>.</summary>
    public string? Content { get; init; }

    /// <summary>What the attachment is to the document — can contain <c>{{expressions}}</c>.</summary>
    public string? Description { get; init; }

    public AttachmentRelationship Relationship { get; init; }
}
