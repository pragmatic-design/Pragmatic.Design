using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

// Drawing a measured row: whole, or broken across pages with the header repeated.
internal sealed partial class TableLayout
{
    /// <summary>
    ///     Draws a row, across pages when it must: the lines that fit on this page, then the rest on the
    ///     next after the repeated header, each fragment with its own borders, as Typst breaks rows. A row
    ///     taller than a page is laid out all the same.
    /// </summary>
    private void DrawBreakable(MeasuredRow row, double[] widths, MeasuredRow? header, bool repeatHeader)
    {
        // The table's first row, with no header before it: the heading above the table moves with it.
        if (_layout.HasPendingHeadings)
            _layout.EnsureRoom(row.FragmentHeight(0, 1) + row.FootnoteNeed);

        // The row's footnotes take their room at the foot of the page it starts on (the whole row's, even
        // when the row breaks: the fragments' notes are not told apart).
        var page = _layout.Page;
        if (row.Height + row.FootnoteNeed <= page.Remaining)
        {
            Draw(row, widths, 0, row.LineCount);
            return;
        }

        var from = 0;
        while (from < row.LineCount)
        {
            page = _layout.Page;
            var to = row.LinesThatFit(from, page.Remaining - row.FootnoteNeed);
            if (to <= from)
            {
                // Not even one more line here: the rest moves to a new page.
                if (page.Y > page.Geometry.Top)
                {
                    _layout.BreakPage();
                    if (header is not null && repeatHeader)
                        Draw(header, widths, 0, header.LineCount);
                    continue;
                }

                to = from + 1; // an empty page takes at least one line, whatever its height
            }

            Draw(row, widths, from, to);
            from = to;
        }
    }

    /// <summary>Draws lines <paramref name="from" /> to <paramref name="to" /> (exclusive) of a row: the whole row, or one fragment of it.</summary>
    private void Draw(MeasuredRow row, double[] widths, int from, int to)
    {
        var page = _layout.Page;
        var top = page.Y;
        var columnX = _columnX;
        var height = row.FragmentHeight(from, to);
        var whole = from == 0 && to >= row.LineCount;
        var contentTop = top + (from == 0 ? LayoutDefaults.TableInset : 0);
        var contentHeight = height - (from == 0 ? LayoutDefaults.TableInset : 0) - (to >= row.LineCount ? LayoutDefaults.TableInset : 0);

        // The row is drawn relative to its own top-left corner, so its bytes repeat from row to row.
        page.BeginOrigin(columnX[0], top);
        foreach (var cell in row.Cells)
        {
            var left = columnX[cell.Column];
            if (cell.Background is { } background)
                page.FillBackground(left, top, cell.Width, height, background);
            // A cell starting a row span has no bottom border: the rows below continue it.
            Stroke(cell.Border, left, top, cell.Width, height, bottom: !cell.SpansDown);

            // The cell's text, as a paragraph of its own; a cell broken across pages is one on each.
            _layout.Tree.Open("P");
            DrawCell(cell, row, left, whole, contentTop, contentHeight, from, to);
            _layout.Tree.Close();
        }

        // Columns under a row span from above: its background and side borders go on, the bottom closes it.
        foreach (var continuation in row.Continuations)
        {
            var left = columnX[continuation.Column];
            if (continuation.Info.Background is { } background)
                page.FillBackground(left, top, continuation.Info.Width, height, background);
            Stroke(continuation.Info.Border, left, top, continuation.Info.Width, height, top: false, bottom: continuation.Last);
        }

        // Columns the row does not fill still get their borders, so the grid is whole.
        var covered = _covered;
        Array.Clear(covered);
        foreach (var cell in row.Cells)
        {
            for (var c = cell.Column; c < cell.Column + cell.Span; c++)
                covered[c] = true;
        }

        foreach (var continuation in row.Continuations)
        {
            for (var c = continuation.Column; c < widths.Length && columnX[c] < columnX[continuation.Column] + continuation.Info.Width - 0.01; c++)
                covered[c] = true;
        }

        var rowBorder = row.Cells.Count > 0 ? row.Cells[0].Border : CellBorder.Default;
        for (var c = 0; c < widths.Length; c++)
        {
            if (!covered[c])
                Stroke(rowBorder, columnX[c], top, widths[c], height);
        }

        page.EndOrigin();
        page.Y = top + height;

        void Stroke(CellBorder border, double x, double y, double w, double h, bool top = true, bool bottom = true)
            => page.StrokeEdges(x, y, w, h, border.Width, border.Style, border.Color, top, true, bottom, true, centred: true);
    }

    /// <summary>A cell's lines <paramref name="from" /> to <paramref name="to" />: on the row's line grid, or, in a whole row, moved down by its vertical alignment.</summary>
    private void DrawCell(in MeasuredCell cell, MeasuredRow row, double left, bool whole, double contentTop, double contentHeight, int from, int to)
    {
        var page = _layout.Page;
        if (whole && cell.VerticalAlign != CellVerticalAlign.Top)
        {
            // Its own lines, moved down by the room left in the row.
            var offset = Math.Max(0, contentHeight - cell.ContentHeight) * (cell.VerticalAlign == CellVerticalAlign.Middle ? 0.5 : 1);
            var y = contentTop + offset;
            for (var j = 0; j < cell.Lines.Count; j++)
            {
                var line = cell.Lines[j];
                y += (line.Items.Count == 0 ? cell.Style.FontSize * 0.7 : line.Ascent) + (j > 0 ? cell.Style.GapBefore(line.Ascent) : 0);
                page.DrawLine(line, left + LayoutDefaults.TableInset, y);
            }

            return;
        }

        var gridY = contentTop;
        for (var j = from; j < to && j < cell.Lines.Count; j++)
        {
            // The baseline sits at the bottom of the row's line j; a shorter line's ascent is within it.
            gridY += row.LineHeights[j];
            page.DrawLine(cell.Lines[j], left + LayoutDefaults.TableInset, gridY);
        }
    }
}
