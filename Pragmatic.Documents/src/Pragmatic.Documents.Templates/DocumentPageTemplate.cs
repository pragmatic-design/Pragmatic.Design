using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templates.Nodes;

namespace Pragmatic.Documents.Templates;

/// <summary>
/// A page template within a <see cref="DocumentTemplate"/>.
/// </summary>
public sealed record DocumentPageTemplate
{
    public IReadOnlyList<DocumentNodeTemplate>? Header { get; init; }
    public IReadOnlyList<DocumentNodeTemplate>? Footer { get; init; }
    public IReadOnlyList<DocumentNodeTemplate> Content { get; init; } = [];

    /// <summary>The section's watermark, replacing the document's; its text and image can contain <c>{{expressions}}</c>.</summary>
    public Watermark? Watermark { get; init; }

    /// <summary>How the section's pages are labelled; null continues the section before's.</summary>
    public PageLabel? PageLabel { get; init; }
}
