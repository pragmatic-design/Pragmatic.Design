using System.Globalization;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Inline content: runs, fields, links, and footnotes with their entries at the foot of the page.</summary>
internal sealed partial class DocumentLayout
{
    /// <summary>Footnotes are numbered through the document, in the order their marks are shaped.</summary>
    private int _footnoteCount;

    /// <summary>Adds a node's inline items: text runs with the cascade applied, fields as text, links and bookmarks as their children.</summary>
    internal void Inline(DocumentNode node, TextStyle inherited, List<InlineItem> items, FieldContext fields)
    {
        switch (node)
        {
            case TextNode text:
                _shaper.Shape(text.Content, inherited.Apply(text.Style), items);
                break;
            case FieldNode field:
                if (field.FieldType is FieldType.Page or FieldType.NumPages && fields.NumPages is null)
                {
                    // In the body the line is not placed yet: the page number is this page's or the next's
                    // (room for the wider of the two, the value right-aligned at the end); the page count is
                    // unknown until the end, so it gets room for three digits, the value at the left of it.
                    var late = field.FieldType == FieldType.Page
                        ? new LateField(LateFieldKind.Page)
                        : new LateField(LateFieldKind.PageCount, AlignLeft: true);
                    var room = field.FieldType == FieldType.Page ? new string('9', (_page!.PageNumber + 1).ToString(CultureInfo.InvariantCulture).Length) : "999";
                    items.Add(_shaper.ShapeLate(late, room, inherited.Apply(field.Style)));
                    break;
                }

                _shaper.Shape(FieldText(field, fields), inherited.Apply(field.Style), items);
                break;
            case HyperlinkNode link:
                var linked = inherited.Apply(link.Style) with { Link = link.Href };
                for (var i = 0; i < link.Children.Count; i++)
                    Inline(link.Children[i], linked, items, fields);
                break;
            case BookmarkNode bookmark:
                if (_page is not null)
                    _destinations[bookmark.Name] = Here;
                var marked = inherited.Apply(bookmark.Style);
                for (var i = 0; i < bookmark.Children.Count; i++)
                    Inline(bookmark.Children[i], marked, items, fields);
                break;
            case HeadingNode heading:
                // A heading used inline is bold text, as today's engine renders it.
                var bold = inherited.Apply(heading.Style) with { Weight = 700 };
                if (heading.Children is { } children)
                {
                    for (var i = 0; i < children.Count; i++)
                        Inline(children[i], bold, items, fields);
                }
                else
                {
                    _shaper.Shape(heading.Content, bold, items);
                }

                break;
            case ParagraphNode paragraph:
                var paragraphStyle = inherited.Apply(paragraph.Style);
                for (var i = 0; i < paragraph.Children.Count; i++)
                    Inline(paragraph.Children[i], paragraphStyle, items, fields);
                break;
            case ContainerNode container:
                var containerStyle = inherited.Apply(container.Style);
                for (var i = 0; i < container.Children.Count; i++)
                    Inline(container.Children[i], containerStyle, items, fields);
                break;
            case FootnoteNode footnote:
                items.Add(FootnoteMark(footnote, inherited.Apply(footnote.Style)));
                break;
            default:
                throw new PdfRenderException($"{node.GetType().Name} cannot be laid out inline.");
        }
    }

    /// <summary>
    ///     A footnote's mark, the next number as a superscript, carrying its entry laid out for the foot
    ///     of the page: the number again, a small gap, the note at 0.85 em with the first line indented.
    /// </summary>
    private InlineItem FootnoteMark(FootnoteNode footnote, TextStyle style)
    {
        if (_page is null)
            throw new PdfRenderException("A footnote cannot be laid out in a header or footer.");

        var number = (++_footnoteCount).ToString(CultureInfo.InvariantCulture);
        var markStyle = style with { VerticalPosition = VerticalPosition.Superscript, Link = null };
        var mark = _shaper.ShapeWord(number, markStyle, false);

        var entryStyle = style with { FontSize = style.FontSize * LayoutDefaults.FootnoteSize, VerticalPosition = VerticalPosition.None, Link = null, Highlight = null };
        var items = _pool.RentItems();
        items.Add(_shaper.ShapeWord(number, entryStyle with { VerticalPosition = VerticalPosition.Superscript }, false));
        items.Add(new InlineItem([], entryStyle, entryStyle.FontSize * LayoutDefaults.FootnoteNumberGap, false, ""));
        _shaper.Shape(footnote.Content, entryStyle, items);
        var lines = _pool.RentLines();
        var indent = entryStyle.FontSize * LayoutDefaults.FootnoteIndent;
        LineBreaker.Break(items, _page.Geometry.ContentWidth, indent, TextAlign.Left, _shaper, _pool, lines);
        _pool.Return(items);

        var height = 0.0;
        for (var i = 0; i < lines.Count; i++)
            height += lines[i].Ascent + (i > 0 ? entryStyle.FontSize * LayoutDefaults.FootnoteLeading : 0);
        var entry = new FootnoteEntry(lines, entryStyle, indent, height);
        return new InlineItem(mark.Runs, markStyle, mark.Width, false, number) { Footnote = entry };
    }

    /// <summary>
    ///     What the foot of the page grows by when this line is drawn: its footnotes' entries, each with
    ///     its gap, and the clearance and separator when the page has none yet. <paramref name="notesOnPage" />
    ///     counts along, so a caller measuring several lines passes it through.
    /// </summary>
    internal static double FootnoteNeed(Line line, ref int notesOnPage)
    {
        var need = 0.0;
        foreach (var item in line.Items)
        {
            if (item.Footnote is not { } note)
                continue;
            need += LayoutDefaults.FootnoteAreaBefore(notesOnPage == 0) + note.Height;
            notesOnPage++;
        }

        return need;
    }

    /// <summary>
    ///     The page's footnote area, as the page closes: clearance, the separator, then every entry after
    ///     its gap, ending on the content's bottom edge. The entries' lines go back to the pool.
    /// </summary>
    private void DrawFootnotes()
    {
        var page = _page!;
        if (page.Footnotes.Count == 0)
            return;
        var geometry = page.Geometry;
        var em = LayoutDefaults.FontSize;
        var y = geometry.ContentBottom - page.FootnoteHeight + em * LayoutDefaults.FootnoteClearance;
        page.DrawRule(geometry.Left, y, geometry.ContentWidth * LayoutDefaults.FootnoteSeparatorLength, LayoutDefaults.FootnoteSeparatorStroke, Rgb.Black);
        y += LayoutDefaults.FootnoteSeparatorStroke;
        foreach (var note in page.Footnotes)
        {
            y += em * LayoutDefaults.FootnoteGap;
            var leading = note.Style.FontSize * LayoutDefaults.FootnoteLeading;
            _tree.BeginInterjection("Note");
            for (var i = 0; i < note.Lines.Count; i++)
            {
                y += note.Lines[i].Ascent + (i > 0 ? leading : 0);
                page.DrawLine(note.Lines[i], geometry.Left + (i == 0 ? note.Indent : 0), y);
            }

            _tree.EndInterjection();
            _pool.Return(note.Lines);
        }
    }

    /// <summary>Lines of a node list laid out as one paragraph, for cells, headers and footers. Rented: the caller returns them to <see cref="Pool" />.</summary>
    internal List<Line> ParagraphLines(IReadOnlyList<DocumentNode> nodes, TextStyle style, double width, FieldContext fields, TextAlign align = TextAlign.Left)
    {
        var items = _pool.RentItems();
        // Indexed, not foreach: an interface enumerator is a heap object, and this runs once per table cell.
        for (var i = 0; i < nodes.Count; i++)
            Inline(nodes[i], style, items, fields);
        var lines = _pool.RentLines();
        LineBreaker.Break(items, width, 0, align, _shaper, _pool, lines);
        _pool.Return(items);
        return lines;
    }

    internal static double ParagraphHeight(List<Line> lines, TextStyle style)
    {
        var height = 0.0;
        for (var i = 0; i < lines.Count; i++)
            height += lines[i].Ascent + (i > 0 ? style.GapBefore(lines[i].Ascent) : 0);
        return height;
    }
}
