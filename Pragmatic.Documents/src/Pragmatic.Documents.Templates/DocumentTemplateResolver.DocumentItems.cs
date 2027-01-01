using System.Text;
using Pragmatic.Documents.Model;
using Pragmatic.Documents.Templating.Data;
using Pragmatic.Documents.Templating.Expressions;
using Pragmatic.Documents.Templates.Nodes;

namespace Pragmatic.Documents.Templates;

/// <summary>What a document carries besides its content: watermarks, page labels, attachments, fields, and a node's style.</summary>
public sealed partial class DocumentTemplateResolver
{
    /// <summary>A watermark with its text and image resolved; null stays null.</summary>
    private async ValueTask<Watermark?> ResolveWatermarkAsync(Watermark? watermark, TemplateDataContext data, CancellationToken ct)
    {
        if (watermark is null)
            return null;
        return watermark with
        {
            Text = watermark.Text is { } text ? await ResolveStringAsync(text, data, ct) : null,
            Image = watermark.Image is { } image ? await ResolveStringAsync(image, data, ct) : null,
        };
    }

    /// <summary>A page label with its prefix resolved; null stays null.</summary>
    private async ValueTask<PageLabel?> ResolvePageLabelAsync(PageLabel? label, TemplateDataContext data, CancellationToken ct)
    {
        if (label?.Prefix is not { } prefix)
            return label;
        return label with { Prefix = await ResolveStringAsync(prefix, data, ct) };
    }

    private async ValueTask<List<DocumentAttachment>> ResolveAttachmentsAsync(IReadOnlyList<AttachmentTemplate> attachments, TemplateDataContext data, CancellationToken ct)
    {
        var resolved = new List<DocumentAttachment>(attachments.Count);
        foreach (var attachment in attachments)
            resolved.Add(await ResolveAttachmentAsync(attachment, data, ct));
        return resolved;
    }

    private async ValueTask<DocumentAttachment> ResolveAttachmentAsync(AttachmentTemplate attachment, TemplateDataContext data, CancellationToken ct)
    {
        var fileName = await ResolveStringAsync(attachment.FileName, data, ct);
        if ((attachment.Source is null) == (attachment.Content is null))
            throw new TemplateParseException($"The attachment '{fileName}' takes its content from exactly one of a data source and a text.");

        byte[] content;
        if (attachment.Source is { } source)
        {
            content = await data.ResolveAsync(source, ct) switch
            {
                byte[] bytes => bytes,
                ReadOnlyMemory<byte> memory => memory.ToArray(),
                string text => Encoding.UTF8.GetBytes(text),
                null => throw new TemplateParseException($"The attachment '{fileName}' reads its content from '{source}', which has no value."),
                var other => throw new TemplateParseException($"The attachment '{fileName}' reads its content from '{source}', which is a {other.GetType().Name}: it must be bytes or text."),
            };
        }
        else
        {
            content = Encoding.UTF8.GetBytes(await ResolveStringAsync(attachment.Content!, data, ct));
        }

        return new DocumentAttachment
        {
            FileName = fileName,
            Content = content,
            MimeType = attachment.MimeType,
            Description = attachment.Description is { } description ? await ResolveStringAsync(description, data, ct) : null,
            Relationship = attachment.Relationship,
        };
    }

    private async ValueTask<FieldNode> ResolveFieldAsync(FieldTemplate field, TemplateDataContext data, CancellationToken ct) => new()
    {
        FieldType = field.Type,
        Format = field.Format is { } format ? await ResolveStringAsync(format, data, ct) : null,
    };

    /// <summary>The template's style on the node it resolved to; a template that resolves to several nodes has none to give.</summary>
    private static IReadOnlyList<DocumentNode>? Styled(DocumentNodeTemplate template, IReadOnlyList<DocumentNode>? nodes)
    {
        if (template.Style is not { } style)
            return nodes;
        if (template is ForEachTemplate or PartialTemplate)
            throw new TemplateParseException($"A {template.GetType().Name} resolves to the nodes inside it and has no style of its own: set the style on those nodes.");
        return nodes is [var node] ? [node with { Style = style }] : nodes;
    }
}
