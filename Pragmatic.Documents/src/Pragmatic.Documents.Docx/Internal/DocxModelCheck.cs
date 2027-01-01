using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Docx.Internal;

/// <summary>
///     What a model asks for that WordprocessingML cannot say, found before anything is written, so a refusal leaves no half
///     package in the caller's stream: a watermark or an attachment the options do not ignore; pagination rules on a block Word
///     paginates only as paragraphs; orphans and widows Word's single widow control cannot express; a section page number
///     where Word has no field that gives it.
/// </summary>
internal static class DocxModelCheck
{
    public static void Check(DocumentModel model, DocxRenderOptions options)
    {
        if (!options.IgnoreAttachments && model.Attachments is { Count: > 0 } attachments)
        {
            var more = attachments.Count > 1 ? $" and {attachments.Count - 1} more" : "";
            throw new DocxRenderException(
                $"The document attaches '{attachments[0]?.FileName}'{more}: DOCX has no place for an attached file a reader can open. "
                + "Set DocxRenderOptions.IgnoreAttachments to leave them out.");
        }

        if (!options.IgnoreWatermarks)
        {
            if (model.Watermark is not null)
                throw Watermark("The document has a watermark");
            for (var i = 0; i < model.Pages.Count; i++)
            {
                if (model.Pages[i].Watermark is not null)
                    throw Watermark($"The section {i + 1} has a watermark");
            }
        }

        for (var i = 0; i < model.Pages.Count; i++)
        {
            var page = model.Pages[i];
            var restarts = i == 0 || page.PageLabel is not null;
            foreach (var part in (IReadOnlyList<DocumentNode>?[])[page.Content, page.Header, page.Footer, page.FirstPageHeader, page.FirstPageFooter])
            {
                foreach (var node in part ?? [])
                    Node(node, i, restarts, block: true);
            }
        }
    }

    private static DocxRenderException Watermark(string what)
        => new($"{what}: this renderer does not write watermarks to DOCX. Set DocxRenderOptions.IgnoreWatermarks to leave them out.");

    /// <summary>Whether a block is written as one paragraph, whose properties carry the pagination rules.</summary>
    private static bool IsParagraph(DocumentNode node) => node is TextNode or ParagraphNode or HeadingNode or HyperlinkNode or ImageNode or FieldNode;

    private static void Node(DocumentNode node, int section, bool restarts, bool block)
    {
        if (block)
            Pagination(node);
        if (node is FieldNode { FieldType: FieldType.SectionPage } && !restarts)
        {
            throw new DocxRenderException(
                $"A SectionPage field in section {section + 1}, which continues the page numbering of the section before: Word has no field for "
                + "the page within such a section. Give the section a PageLabel, so its numbering starts again and the page number is the section's.");
        }

        switch (node)
        {
            case ParagraphNode paragraph:
                Inline(paragraph.Children, section, restarts);
                break;
            case HeadingNode { Children: { } children }:
                Inline(children, section, restarts);
                break;
            case HyperlinkNode link:
                Inline(link.Children, section, restarts);
                break;
            case BookmarkNode bookmark:
                foreach (var child in bookmark.Children)
                    Node(child, section, restarts, block);
                break;
            case ContainerNode container:
                foreach (var child in container.Children)
                    Node(child, section, restarts, block: true);
                break;
            case TableNode table:
                foreach (var row in table.Header is { } header ? [header, .. table.Rows] : table.Rows)
                {
                    foreach (var cell in row.Cells)
                    {
                        foreach (var child in cell.Content)
                            Node(child, section, restarts, block: true);
                    }
                }

                break;
            case ListNode list:
                List(list, section, restarts);
                break;
        }
    }

    private static void Inline(IReadOnlyList<DocumentNode> nodes, int section, bool restarts)
    {
        foreach (var node in nodes)
            Node(node, section, restarts, block: false);
    }

    private static void List(ListNode list, int section, bool restarts)
    {
        foreach (var item in list.Items)
        {
            Inline(item.Content, section, restarts);
            if (item.SubList is { } sub)
                List(sub, section, restarts);
        }
    }

    private static void Pagination(DocumentNode node)
    {
        if (node.Style is not { } style)
            return;
        if (!IsParagraph(node))
        {
            var rule = style.KeepTogether is not null ? nameof(NodeStyle.KeepTogether)
                : style.KeepWithNext is not null ? nameof(NodeStyle.KeepWithNext)
                : style.PageBreakBefore is not null ? nameof(NodeStyle.PageBreakBefore)
                : style.Orphans is not null ? nameof(NodeStyle.Orphans)
                : style.Widows is not null ? nameof(NodeStyle.Widows)
                : null;
            if (rule is not null)
            {
                throw new DocxRenderException(
                    $"A {node.GetType().Name} sets {rule}: Word paginates paragraphs, and this renderer writes the pagination rules on the blocks it "
                    + "writes as one paragraph (text, paragraph, heading, hyperlink, image, field). Set the rule on the paragraphs inside it.");
            }

            return;
        }

        if (style.Orphans is null && style.Widows is null)
            return;
        var (orphans, widows) = (style.Orphans ?? 1, style.Widows ?? 1);
        if ((orphans, widows) is not ((1, 1) or (2, 2)))
        {
            throw new DocxRenderException(
                $"A {node.GetType().Name} sets orphans {orphans} and widows {widows}: Word's widow control is one switch, which keeps two lines "
                + "at both ends or none. Set both to 2, or both to 1.");
        }
    }
}
