using System.Globalization;
using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>Lists: markers, items, and the lists inside them.</summary>
internal sealed partial class DocumentLayout
{
    /// <summary>
    ///     A list as the native engine laid it out: the markers in a column as wide as the widest, a number
    ///     aligned at its end, the text half an em after it, and a list inside an item starting where the
    ///     item's text does. <paramref name="start" /> is that start, from the content's left edge.
    /// </summary>
    private void List(ListNode list, TextStyle inherited, int depth, double start = 0)
    {
        var style = inherited.Apply(list.Style);
        var box = BlockBox.From(list.Style);
        var (x, width) = Extent(box);
        if (depth == 0)
            BeforeBlock(style.FontSize * LayoutDefaults.ParagraphSpacing, box);
        var column = 0.0;
        for (var n = 1; n <= list.Items.Count; n++)
            column = Math.Max(column, MarkerWidth(list.Ordered, n, style));
        var indent = start + column + style.FontSize * LayoutDefaults.ListBodyIndent;
        var number = 1;
        // L, then per item LI holding its marker (Lbl) and its body (LBody), a nested list inside the body (§14.8.4.3.3).
        _tree.Open("L");
        foreach (var item in list.Items)
        {
            _tree.Open("LI");
            var marker = Marker(list.Ordered, number);
            var markerItems = _pool.RentItems();
            _shaper.Shape(marker, style, markerItems);
            var markerLine = _pool.RentLine();
            markerLine.Items.Add(markerItems[0]);
            markerLine.Offsets.Add(0);
            markerLine.Width = markerItems[0].Width;
            var items = _pool.RentItems();
            for (var i = 0; i < item.Content.Count; i++)
                Inline(item.Content[i], style, items, Fields);

            var lines = _pool.RentLines();
            LineBreaker.Break(items, Math.Max(1, width - indent), 0, TextAlign.Left, _shaper, _pool, lines);
            markerLine.Ascent = lines[0].Ascent;
            // Every item but a top-level list's first is a line below the one before it, its own or a nested list's.
            if (depth > 0 || number > 1)
                BeforeBlock(style.FontSize * LayoutDefaults.Leading);
            number++;

            for (var i = 0; i < lines.Count; i++)
            {
                var height = lines[i].Ascent + (i > 0 ? style.GapBefore(lines[i].Ascent) : 0);
                var notes = _page!.Footnotes.Count;
                var need = FootnoteNeed(lines[i], ref notes);
                if (i == 0)
                {
                    EnsureRoom(height + need);
                }
                else if (_page.Remaining < height + need && _page.Y > _page.Geometry.Top)
                {
                    NewPage();
                    height = lines[i].Ascent;
                }

                _page!.Y += height;
                if (i == 0)
                {
                    _tree.Open("Lbl");
                    _page.DrawLine(markerLine, x + start + column - markerLine.Width, _page.Y);
                    _tree.Close();
                    _tree.Open("LBody");
                }

                _page.DrawLine(lines[i], x + indent, _page.Y);
            }

            _pool.Return(lines);
            _pool.Return([markerLine]);
            _pool.Return(items);
            _pool.Return(markerItems);

            if (item.SubList is { } sub)
                List(sub, style, depth + 1, indent);
            _tree.Close(); // LBody
            _tree.Close(); // LI
        }

        _tree.Close(); // L
        if (depth == 0)
            AfterBlock(box);
    }

    private static string Marker(bool ordered, int number) =>
        ordered ? string.Create(CultureInfo.InvariantCulture, $"{number}.") : "•";

    private double MarkerWidth(bool ordered, int number, TextStyle style)
    {
        var items = _pool.RentItems();
        _shaper.Shape(Marker(ordered, number), style, items);
        var width = items[0].Width;
        _pool.Return(items);
        return width;
    }
}
