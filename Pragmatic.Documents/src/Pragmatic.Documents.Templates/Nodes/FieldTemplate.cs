using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Templates.Nodes;

/// <summary>A field the renderer fills in: a page number, a page count, the date, the document's title. Resolves to a <see cref="FieldNode" />.</summary>
public sealed record FieldTemplate : DocumentNodeTemplate
{
    public required FieldType Type { get; init; }

    /// <summary>The format of a date or time field — can contain <c>{{expressions}}</c>.</summary>
    public string? Format { get; init; }
}
