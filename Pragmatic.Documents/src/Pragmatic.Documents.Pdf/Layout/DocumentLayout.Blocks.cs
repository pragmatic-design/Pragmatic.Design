using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     The blocks: headings (placed with what follows them), paragraphs, lists, images, barcodes, rules.
///     Each takes its style's box: margins narrow it and space it, padding, border and background frame
///     it; a text block that breaks across pages gets a frame on every page.
/// </summary>
internal sealed partial class DocumentLayout
{
    /// <summary>
    ///     A heading laid out but not yet placed: it goes where the next block starts, so it never ends a
    ///     page alone, as Typst's sticky blocks move to the next page with what they stick to.
    /// </summary>
    private sealed record PendingHeading(int Level, string Title, List<Line> Lines, TextStyle Style, BlockBox Box, double X, double Width, double Above);

    private readonly List<PendingHeading> _pendingHeadings = [];

    /// <summary>The gap the next block asked for, to take below the pending headings once they are placed.</summary>
    private double _pendingGapBelow;

    internal bool HasPendingHeadings => _pendingHeadings.Count > 0;

    /// <summary>The horizontal extent of a block inside its margins: where it starts and how wide it is.</summary>
    private (double X, double Width) Extent(in BlockBox box)
    {
        var geometry = _page!.Geometry;
        return (geometry.Left + box.MarginLeft, Math.Max(1, geometry.ContentWidth - box.MarginLeft - box.MarginRight));
    }

    private void Heading(HeadingNode heading, TextStyle inherited)
    {
        var level = Math.Clamp(heading.Level, 1, LayoutDefaults.HeadingSizes.Length);
        var baseSize = inherited.FontSize;
        var style = inherited with { FontSize = baseSize * LayoutDefaults.HeadingSizes[level - 1], Weight = 700 };
        style = style.Apply(heading.Style);
        var box = BlockBox.From(heading.Style);
        var above = _spacingBelowPrevious ?? Math.Max(_marginBelowPrevious, box.MarginTop ?? baseSize * LayoutDefaults.HeadingAbove[level - 1]);
        _spacingBelowPrevious = null;
        _marginBelowPrevious = 0;

        var items = _pool.RentItems();
        if (heading.Children is { } children)
        {
            foreach (var child in children)
                Inline(child, style, items, Fields);
        }
        else
        {
            _shaper.Shape(heading.Content, style, items);
        }

        var (x, width) = Extent(box);
        var lines = _pool.RentLines();
        LineBreaker.Break(items, Math.Max(1, width - box.Left - box.Right), 0, heading.Style?.TextAlign ?? TextAlign.Left, _shaper, _pool, lines);
        _pool.Return(items);
        _pendingHeadings.Add(new PendingHeading(level, heading.Content, lines, style, box, x, width, above));
        // A heading sets the space to what follows; that overrides the next block's own.
        _spacingBelowPrevious = box.MarginBottom ?? baseSize * LayoutDefaults.HeadingBelow;
    }

    /// <summary>The height the pending headings take from where the flow is, the gap below them included; zero when there are none.</summary>
    private double PendingHeadingsHeight()
    {
        if (_pendingHeadings.Count == 0)
            return 0;
        var height = _pendingGapBelow;
        for (var i = 0; i < _pendingHeadings.Count; i++)
        {
            var pending = _pendingHeadings[i];
            if (i > 0 || _page!.Y > _page.Geometry.Top)
                height += pending.Above;
            height += pending.Box.Top + ParagraphHeight(pending.Lines, pending.Style) + pending.Box.Bottom;
        }

        return height;
    }

    /// <summary>Draws the pending headings where the flow is, then the gap the next block asked for. The caller has checked the room.</summary>
    private void PlacePendingHeadings()
    {
        if (_pendingHeadings.Count == 0)
            return;
        foreach (var pending in _pendingHeadings)
        {
            if (_page!.Y > _page.Geometry.Top)
                _page.Y += pending.Above;
            RegisterHeading(pending.Level, pending.Title);
            _tree.BeginInterjection("H" + pending.Level.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var box = pending.Box;
            if (box.HasFrame)
                _page.DrawFrame(box, pending.X, _page.Y, pending.Width, box.Top + ParagraphHeight(pending.Lines, pending.Style) + box.Bottom);
            _page.Y += box.Top;
            for (var i = 0; i < pending.Lines.Count; i++)
            {
                _page.Y += pending.Lines[i].Ascent + (i > 0 ? pending.Style.GapBefore(pending.Lines[i].Ascent) : 0);
                _page.DrawLine(pending.Lines[i], pending.X + box.Left, _page.Y);
            }

            _page.Y += box.Bottom;
            _tree.EndInterjection();
            _pool.Return(pending.Lines);
        }

        _pendingHeadings.Clear();
        _page!.Y += _pendingGapBelow;
        _pendingGapBelow = 0;
    }

    private void Paragraph(IReadOnlyList<DocumentNode> children, TextStyle inherited, NodeStyle? blockStyle, TextAlign align)
    {
        var style = inherited.Apply(blockStyle);
        var box = BlockBox.From(blockStyle);
        var (x, width) = Extent(box);
        var lines = BreakParagraph(children, style, blockStyle, box, align);
        BeforeBlock(style.FontSize * LayoutDefaults.ParagraphSpacing, box);
        _tree.Open("P");
        FlowBlock(lines, style, box, x, width, Units.Pt(blockStyle?.FirstLineIndent ?? 0), blockStyle?.Orphans ?? 1, blockStyle?.Widows ?? 1);
        _tree.Close();
        AfterBlock(box);
        _pool.Return(lines);
    }

    /// <summary>A text block's inline content, shaped and broken into lines inside its box; the lines are rented from the pool.</summary>
    private List<Line> BreakParagraph(IReadOnlyList<DocumentNode> children, TextStyle style, NodeStyle? blockStyle, in BlockBox box, TextAlign? align = null)
    {
        var items = _pool.RentItems();
        for (var i = 0; i < children.Count; i++)
            Inline(children[i], style, items, Fields);

        var (_, width) = Extent(box);
        var lines = _pool.RentLines();
        LineBreaker.Break(items, Math.Max(1, width - box.Left - box.Right), Units.Pt(blockStyle?.FirstLineIndent ?? 0), align ?? blockStyle?.TextAlign ?? TextAlign.Left, _shaper, _pool, lines);
        _pool.Return(items);
        return lines;
    }

    /// <summary>
    ///     Draws a text block's lines down the page, in fragments: as many lines as fit, framed when the
    ///     block has a frame, then the rest on the next page. Lines are the unit of breaking; a line whose
    ///     footnotes do not fit under it moves with them. A break leaves at least <paramref name="orphans" />
    ///     lines at the foot of a page and carries at least <paramref name="widows" /> to the next: the block
    ///     starts on the next page when its first lines cannot stay, and a page gives up lines to the next
    ///     when its last would be too few; a block with fewer lines than both together does not break.
    /// </summary>
    private void FlowBlock(List<Line> lines, TextStyle style, in BlockBox box, double x, double width, double firstLineIndent = 0, int orphans = 1, int widows = 1)
    {
        var top = box.Top;
        var bottom = box.Bottom;
        orphans = Math.Max(1, orphans);
        widows = Math.Max(1, widows);
        var i = 0;
        while (i < lines.Count)
        {
            var notes = _page!.Footnotes.Count;
            if (i == 0)
            {
                // The block's first lines, with the headings waiting for them: as many as may end a page, or
                // all of them when the block is too short to break at all.
                var first = lines.Count < orphans + widows ? lines.Count : orphans;
                var room = top + bottom;
                for (var k = 0; k < first; k++)
                    room += lines[k].Ascent + (k > 0 ? style.GapBefore(lines[k].Ascent) : 0) + FootnoteNeed(lines[k], ref notes);
                if (room <= PageContentHeight)
                    EnsureRoom(room);
                else
                    EnsureRoom(top + lines[0].Ascent + FootnoteNeed(lines[0], ref notes) + bottom);
                notes = _page.Footnotes.Count;
            }

            // The lines that fit on this page from i on: at least one when the page is empty.
            var remaining = _page.Remaining;
            var height = top;
            var j = i;
            for (; j < lines.Count; j++)
            {
                var lineHeight = lines[j].Ascent + (j > i ? style.GapBefore(lines[j].Ascent) : 0);
                var need = FootnoteNeed(lines[j], ref notes);
                if (height + lineHeight + need + bottom > remaining && !(j == i && _page.Y <= _page.Geometry.Top))
                    break;
                height += lineHeight;
                remaining -= need;
            }

            if (j == i)
            {
                NewPage();
                continue;
            }

            // A break that would carry too few lines to the next page gives it some of this page's, as long as
            // what stays is not too few itself.
            if (j < lines.Count && lines.Count - j < widows)
            {
                var keep = lines.Count - widows;
                if (keep - i >= (i == 0 ? orphans : 1))
                {
                    j = keep;
                    height = top;
                    for (var k = i; k < j; k++)
                        height += lines[k].Ascent + (k > i ? style.GapBefore(lines[k].Ascent) : 0);
                }
            }

            height += bottom;
            if (box.HasFrame)
                _page.DrawFrame(box, x, _page.Y, width, height);
            _page.Y += top;
            for (var k = i; k < j; k++)
            {
                _page.Y += lines[k].Ascent + (k > i ? style.GapBefore(lines[k].Ascent) : 0);
                _page.DrawLine(lines[k], x + box.Left + (k == 0 ? firstLineIndent : 0), _page.Y);
            }

            _page.Y += bottom;
            i = j;
            // A fragment that is not the last ends its page, even when it stopped short to leave lines for the next.
            if (i < lines.Count)
                NewPage();
        }
    }

    /// <summary>
    ///     An image as a block: at the size the node gives in millimetres (one side keeps the aspect
    ///     ratio when only the other is set), at its pixel size at 72 dpi when it gives none, never wider
    ///     than its box or taller than a page; aligned in the box by the node's style.
    /// </summary>
    private void Image(ImageNode node, TextStyle inherited)
    {
        var box = BlockBox.From(node.Style);
        var (x, width) = Extent(box);
        var maxWidth = Math.Max(1, width - box.Left - box.Right);
        var (name, imageWidth, imageHeight) = ImageSize(node, box);

        var style = inherited.Apply(node.Style);
        BeforeBlock(style.FontSize * LayoutDefaults.ParagraphSpacing, box);
        var height = box.Top + imageHeight + box.Bottom;
        EnsureRoom(height);
        if (box.HasFrame)
            _page!.DrawFrame(box, x, _page.Y, width, height);
        var imageX = Aligned(node.Style?.TextAlign, x + box.Left, maxWidth, imageWidth);
        _tree.Open("Figure", node.Alt);
        _page!.DrawImage(name, imageX, _page.Y + box.Top, imageWidth, imageHeight);
        _tree.Close();
        _page.Y += height;
        AfterBlock(box);
    }

    /// <summary>The resource name of an image block and the size it is drawn at, in points.</summary>
    private (string Name, double Width, double Height) ImageSize(ImageNode node, in BlockBox box)
    {
        var (name, image) = _images.Get(node.Source);
        var geometry = _page!.Geometry;
        var (_, width) = Extent(box);
        var maxWidth = Math.Max(1, width - box.Left - box.Right);
        var maxHeight = Math.Max(1, geometry.ContentBottom - geometry.Top - box.Top - box.Bottom);

        double imageWidth, imageHeight;
        var aspect = (double)image.Width / image.Height;
        if (node.Width is { } w && node.Height is { } h)
            (imageWidth, imageHeight) = (Units.Pt(w), Units.Pt(h));
        else if (node.Width is { } onlyWidth)
            (imageWidth, imageHeight) = (Units.Pt(onlyWidth), Units.Pt(onlyWidth) / aspect);
        else if (node.Height is { } onlyHeight)
            (imageWidth, imageHeight) = (Units.Pt(onlyHeight) * aspect, Units.Pt(onlyHeight));
        else
            (imageWidth, imageHeight) = (image.Width, image.Height);

        if (imageWidth > maxWidth)
            (imageWidth, imageHeight) = (maxWidth, imageHeight * maxWidth / imageWidth);
        if (imageHeight > maxHeight)
            (imageWidth, imageHeight) = (imageWidth * maxHeight / imageHeight, maxHeight);
        return (name, imageWidth, imageHeight);
    }

    /// <summary>The height an image block takes, its frame included.</summary>
    private double ImageBlockHeight(ImageNode node)
    {
        var box = BlockBox.From(node.Style);
        return box.Top + ImageSize(node, box).Height + box.Bottom;
    }

    /// <summary>Where a block of <paramref name="width" /> starts inside <paramref name="available" /> from <paramref name="left" />, by the alignment.</summary>
    private static double Aligned(TextAlign? align, double left, double available, double width) => align switch
    {
        TextAlign.Center => left + (available - width) / 2,
        TextAlign.Right => left + available - width,
        _ => left,
    };

    /// <summary>
    ///     A barcode drawn as vector rectangles: a QR code at 30 × 30 mm by default with a four-module
    ///     quiet zone, a linear code at 60 × 20 mm with ten modules of quiet zone on each side. Sharp at
    ///     any zoom, and no image to carry.
    /// </summary>
    private void Barcode(BarcodeNode node, TextStyle inherited)
    {
        var style = inherited.Apply(node.Style);
        var box = BlockBox.From(node.Style);
        var (x, width) = Extent(box);
        var inner = Math.Max(1, width - box.Left - box.Right);
        var isQr = node.Type == BarcodeType.QrCode;
        var codeWidth = Math.Min(Units.Pt(node.Width ?? (isQr ? 30 : 60)), inner);
        var codeHeight = Units.Pt(node.Height ?? (isQr ? 30 : 20));
        BeforeBlock(style.FontSize * LayoutDefaults.ParagraphSpacing, box);
        var height = box.Top + codeHeight + box.Bottom;
        EnsureRoom(height);
        if (box.HasFrame)
            _page!.DrawFrame(box, x, _page.Y, width, height);
        var left = Aligned(node.Style?.TextAlign, x + box.Left, inner, codeWidth);
        var top = _page!.Y + box.Top;

        // A figure whose alternative text is what the code encodes: what a reader would get by scanning it.
        _tree.Open("Figure", node.Value);
        try
        {
            if (isQr)
            {
                var qr = Pragmatic.Imaging.Codecs.Barcodes.QrCode.Encode(node.Value);
                var modules = qr.Size + 8;
                var module = Math.Min(codeWidth, codeHeight) / modules;
                var originX = left + (codeWidth - module * modules) / 2 + 4 * module;
                var originY = top + (codeHeight - module * modules) / 2 + 4 * module;
                for (var row = 0; row < qr.Size; row++)
                {
                    // Dark modules in a row drawn as one rectangle per run.
                    for (var col = 0; col < qr.Size;)
                    {
                        if (!qr[col, row])
                        {
                            col++;
                            continue;
                        }

                        var run = col;
                        while (run < qr.Size && qr[run, row])
                            run++;
                        _page.FillRectangle(originX + col * module, originY + row * module, (run - col) * module, module, Paint.Black);
                        col = run;
                    }
                }
            }
            else
            {
                var widths = node.Type switch
                {
                    BarcodeType.Code128 => Pragmatic.Imaging.Codecs.Barcodes.LinearBarcodes.Code128(node.Value),
                    BarcodeType.Code39 => Pragmatic.Imaging.Codecs.Barcodes.LinearBarcodes.Code39(node.Value),
                    BarcodeType.Ean13 => Pragmatic.Imaging.Codecs.Barcodes.LinearBarcodes.Ean13(node.Value),
                    BarcodeType.Ean8 => Pragmatic.Imaging.Codecs.Barcodes.LinearBarcodes.Ean8(node.Value),
                    _ => throw new PdfRenderException($"Barcode type {node.Type} is not supported."),
                };
                var total = 20;
                foreach (var w in widths)
                    total += w;
                var module = codeWidth / total;
                var barX = left + 10 * module;
                for (var i = 0; i < widths.Length; i++)
                {
                    if (i % 2 == 0)
                        _page.FillRectangle(barX, top, widths[i] * module, codeHeight, Paint.Black);
                    barX += widths[i] * module;
                }
            }
        }
        catch (ArgumentException error)
        {
            throw new PdfRenderException($"The barcode '{node.Value}' cannot be encoded as {node.Type}: {error.Message}");
        }

        _tree.Close();
        _page.Y += height;
        AfterBlock(box);
    }

    private void Rule(HorizontalRuleNode rule)
    {
        var thickness = Units.Pt(rule.Thickness);
        var box = BlockBox.From(rule.Style);
        var (x, width) = Extent(box);
        BeforeBlock(TextStyle.Default.FontSize * LayoutDefaults.ParagraphSpacing, box);
        EnsureRoom(thickness);
        _page!.DrawRule(x, _page.Y, width, thickness, box.BorderColor);
        _page.Y += thickness;
        AfterBlock(box);
    }
}
