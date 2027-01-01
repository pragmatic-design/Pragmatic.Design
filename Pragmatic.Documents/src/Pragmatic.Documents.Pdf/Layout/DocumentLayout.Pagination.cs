using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The pagination rules a block's style asks for, decided before the block is drawn: a page break before it; the whole block
///     on one page (keep together); the block on the page where the next one starts (keep with next). Each needs a height before
///     anything is drawn, so a block can be measured: broken into lines and summed, as it would be laid out, and drawn nowhere.
///     Orphans and widows are decided where a paragraph breaks, in <see cref="FlowBlock" />.
/// </summary>
internal sealed partial class DocumentLayout
{
    /// <summary>Lays out a run of sibling blocks, applying each one's pagination rules before it is drawn.</summary>
    private void Blocks(IReadOnlyList<DocumentNode> nodes, TextStyle inherited)
    {
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var style = node.Style;
            if (style?.PageBreakBefore == true && !AtPageTop)
                NewPage(keepPendingHeadings: true);

            if (style?.KeepWithNext == true && i + 1 < nodes.Count)
                KeepWithNext(nodes, i, inherited);
            else if (style?.KeepTogether == true)
                KeepTogether(Measure(node, inherited), GapBefore(node, inherited));

            Block(node, inherited);
        }
    }

    /// <summary>Whether nothing is on the page yet: a break there would only leave it empty.</summary>
    private bool AtPageTop => _page!.Y <= _page.Geometry.Top;

    /// <summary>The height a page gives its content, top margin to the foot.</summary>
    private double PageContentHeight => _page!.Geometry.ContentBottom - _page.Geometry.Top;

    /// <summary>
    ///     Starts a new page when <paramref name="height" />, after <paramref name="gap" /> and the headings waiting for it, does
    ///     not fit in what is left and does fit on a page of its own. A block taller than a page starts where it is and splits.
    /// </summary>
    private void KeepTogether(double height, double gap)
    {
        if (AtPageTop && _pendingHeadings.Count == 0)
            return;
        if (height > PageContentHeight - PendingHeadingsHeightOnNewPage())
            return;
        if (_page!.Remaining < PendingHeadingsHeight() + gap + height)
            NewPage(keepPendingHeadings: true);
    }

    /// <summary>
    ///     The block at <paramref name="first" /> and every sibling after it that also keeps with its next, then the start of the
    ///     block they keep with: all on one page, or all moved to the next.
    /// </summary>
    private void KeepWithNext(IReadOnlyList<DocumentNode> nodes, int first, TextStyle inherited)
    {
        var height = 0.0;
        var last = first;
        while (last + 1 < nodes.Count && nodes[last].Style?.KeepWithNext == true)
            last++;
        for (var k = first; k < last; k++)
            height += (k > first ? Gap(nodes[k - 1], nodes[k], inherited) : 0) + Measure(nodes[k], inherited);
        height += Gap(nodes[last - 1], nodes[last], inherited) + MeasureStart(nodes[last], inherited);
        KeepTogether(height, GapBefore(nodes[first], inherited));
    }

    /// <summary>The height of the pending headings when they open a page: no space above the first.</summary>
    private double PendingHeadingsHeightOnNewPage()
    {
        var height = 0.0;
        for (var i = 0; i < _pendingHeadings.Count; i++)
        {
            var pending = _pendingHeadings[i];
            height += (i > 0 ? pending.Above : 0) + pending.Box.Top + ParagraphHeight(pending.Lines, pending.Style) + pending.Box.Bottom;
        }

        return height;
    }

    /// <summary>The space <see cref="BeforeBlock" /> will put above <paramref name="node" /> from where the flow is now.</summary>
    private double GapBefore(DocumentNode node, TextStyle inherited)
    {
        if (AtPageTop && _pendingHeadings.Count == 0)
            return 0;
        node = FirstBlock(node, ref inherited);
        if (node is SpacerNode)
            return 0;
        return _spacingBelowPrevious ?? Math.Max(_marginBelowPrevious, BlockBox.From(node.Style).MarginTop ?? DefaultAbove(node, inherited));
    }

    /// <summary>The space between two sibling blocks, as <see cref="BeforeBlock" /> and <see cref="Heading" /> would set it.</summary>
    private static double Gap(DocumentNode previous, DocumentNode next, TextStyle inherited)
    {
        next = FirstBlock(next, ref inherited);
        if (next is SpacerNode)
            return 0;
        var below = BlockBox.From(previous.Style).MarginBottom;
        if (previous is HeadingNode)
            return below ?? inherited.FontSize * LayoutDefaults.HeadingBelow;
        if (previous is SpacerNode)
            return 0;
        return Math.Max(below ?? 0, BlockBox.From(next.Style).MarginTop ?? DefaultAbove(next, inherited));
    }

    /// <summary>The space a block asks for above itself when its style sets no top margin.</summary>
    private static double DefaultAbove(DocumentNode node, TextStyle inherited) => node switch
    {
        HeadingNode heading => inherited.FontSize * LayoutDefaults.HeadingAbove[Math.Clamp(heading.Level, 1, LayoutDefaults.HeadingAbove.Length) - 1],
        SpacerNode or PageBreakNode or BookmarkNode or ContainerNode => 0,
        HorizontalRuleNode => TextStyle.Default.FontSize * LayoutDefaults.ParagraphSpacing,
        _ => inherited.Apply(node.Style).FontSize * LayoutDefaults.ParagraphSpacing,
    };

    /// <summary>The height a block takes, the space above it left out.</summary>
    private double Measure(DocumentNode node, TextStyle inherited) => node switch
    {
        TextNode text => MeasureText([text], inherited, text.Style, lines: null),
        ParagraphNode paragraph => MeasureText(paragraph.Children, inherited, paragraph.Style, lines: null),
        HyperlinkNode or FieldNode or FootnoteNode => MeasureText([node], inherited, null, lines: null),
        HeadingNode heading => MeasureHeading(heading, inherited),
        ContainerNode container => MeasureRun(container.Children, inherited.Apply(container.Style), start: false),
        BookmarkNode bookmark => MeasureRun(bookmark.Children, inherited, start: false),
        TableNode table => new TableLayout(this, _shaper, _options).Measure(table, inherited),
        ListNode list => MeasureList(list, inherited, 0, items: null),
        SpacerNode spacer => Units.Pt(spacer.Height),
        HorizontalRuleNode rule => Units.Pt(rule.Thickness),
        ImageNode image => ImageBlockHeight(image),
        BarcodeNode barcode => MeasureBarcode(barcode),
        _ => 0,
    };

    /// <summary>
    ///     The height of what must come with a block kept with it: the first line of a text block, the header and first row of a
    ///     table, the first line of a list; the whole of anything that does not break.
    /// </summary>
    private double MeasureStart(DocumentNode node, TextStyle inherited) => node switch
    {
        TextNode text => MeasureText([text], inherited, text.Style, lines: 1),
        ParagraphNode paragraph => MeasureText(paragraph.Children, inherited, paragraph.Style, lines: 1),
        HyperlinkNode or FieldNode or FootnoteNode => MeasureText([node], inherited, null, lines: 1),
        ContainerNode container => MeasureRun(container.Children, inherited.Apply(container.Style), start: true),
        BookmarkNode bookmark => MeasureRun(bookmark.Children, inherited, start: true),
        TableNode table => new TableLayout(this, _shaper, _options).Measure(table, inherited, rows: 1),
        ListNode list => MeasureList(list, inherited, 0, items: 1),
        _ => Measure(node, inherited),
    };

    /// <summary>A text block's height: its frame and its first <paramref name="lines" /> lines (all of them when null).</summary>
    private double MeasureText(IReadOnlyList<DocumentNode> children, TextStyle inherited, NodeStyle? blockStyle, int? lines)
    {
        var style = inherited.Apply(blockStyle);
        var box = BlockBox.From(blockStyle);
        var broken = BreakParagraph(children, style, blockStyle, box);
        var count = Math.Min(lines ?? broken.Count, broken.Count);
        var height = box.Top + box.Bottom;
        for (var i = 0; i < count; i++)
            height += broken[i].Ascent + (i > 0 ? style.GapBefore(broken[i].Ascent) : 0);
        _pool.Return(broken);
        return height;
    }

    private double MeasureHeading(HeadingNode heading, TextStyle inherited)
    {
        var level = Math.Clamp(heading.Level, 1, LayoutDefaults.HeadingSizes.Length);
        var sized = inherited with { FontSize = inherited.FontSize * LayoutDefaults.HeadingSizes[level - 1], Weight = 700 };
        IReadOnlyList<DocumentNode> content = heading.Children ?? [new TextNode { Content = heading.Content }];
        return MeasureText(content, sized, heading.Style, lines: null);
    }

    private static double MeasureBarcode(BarcodeNode barcode)
    {
        var box = BlockBox.From(barcode.Style);
        return box.Top + Units.Pt(barcode.Height ?? (barcode.Type == BarcodeType.QrCode ? 30 : 20)) + box.Bottom;
    }

    /// <summary>The first block a container or bookmark lays out, and the style it inherits there: what decides the space above it.</summary>
    private static DocumentNode FirstBlock(DocumentNode node, ref TextStyle inherited)
    {
        while (true)
        {
            switch (node)
            {
                case ContainerNode { Children.Count: > 0 } container:
                    inherited = inherited.Apply(container.Style);
                    node = container.Children[0];
                    continue;
                case BookmarkNode { Children.Count: > 0 } bookmark:
                    node = bookmark.Children[0];
                    continue;
                default:
                    return node;
            }
        }
    }

    /// <summary>Sibling blocks one under the other with the space between them; only the first's start when <paramref name="start" />.</summary>
    private double MeasureRun(IReadOnlyList<DocumentNode> nodes, TextStyle inherited, bool start)
    {
        if (nodes.Count == 0)
            return 0;
        if (start)
            return MeasureStart(nodes[0], inherited);
        var height = Measure(nodes[0], inherited);
        for (var i = 1; i < nodes.Count; i++)
            height += Gap(nodes[i - 1], nodes[i], inherited) + Measure(nodes[i], inherited);
        return height;
    }

    /// <summary>A list's height as <see cref="List" /> lays it out: the first <paramref name="items" /> items (all when null), nested lists included.</summary>
    private double MeasureList(ListNode list, TextStyle inherited, int depth, int? items, double start = 0)
    {
        var style = inherited.Apply(list.Style);
        var (_, width) = Extent(BlockBox.From(list.Style));
        var column = 0.0;
        for (var n = 1; n <= list.Items.Count; n++)
            column = Math.Max(column, MarkerWidth(list.Ordered, n, style));
        var indent = start + column + style.FontSize * LayoutDefaults.ListBodyIndent;
        var height = 0.0;
        var count = Math.Min(items ?? list.Items.Count, list.Items.Count);
        for (var n = 0; n < count; n++)
        {
            var item = list.Items[n];
            var shaped = _pool.RentItems();
            for (var i = 0; i < item.Content.Count; i++)
                Inline(item.Content[i], style, shaped, Fields);
            var lines = _pool.RentLines();
            LineBreaker.Break(shaped, Math.Max(1, width - indent), 0, TextAlign.Left, _shaper, _pool, lines);
            if (depth > 0 || n > 0)
                height += style.FontSize * LayoutDefaults.Leading;
            var last = items is null ? lines.Count : Math.Min(1, lines.Count);
            for (var i = 0; i < last; i++)
                height += lines[i].Ascent + (i > 0 ? style.GapBefore(lines[i].Ascent) : 0);
            _pool.Return(lines);
            _pool.Return(shaped);
            if (items is null && item.SubList is { } sub)
                height += MeasureList(sub, style, depth + 1, null, indent);
        }

        return height;
    }
}
