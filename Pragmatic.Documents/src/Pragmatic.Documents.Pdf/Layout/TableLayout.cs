using Pragmatic.Documents.Model;
using Pragmatic.Documents.Pdf.Layout.Tagging;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Lays a table out one row at a time: column widths from the model (millimetres, or an equal share
///     of what is left, as Typst's <c>1fr</c>), each row measured, drawn, and forgotten; the header
///     repeated at the top of every page the table continues on. Memory does not grow with the rows.
/// </summary>
/// <remarks>
///     Styles: the table's margins place it; a row's style cascades into its cells; a cell's background
///     (or its row's) fills it; the border of a cell, its row or the table sets width, style and colour,
///     a point of solid black by default; a cell's vertical alignment moves its lines down in the row.
///     Column spans widen a cell over the columns it covers. A row span lets a cell run down the rows
///     that follow, which leave its columns out, as DOCX does: the content is drawn in the first row,
///     which grows to hold it, and the rows below continue its background and side borders.
/// </remarks>
internal sealed partial class TableLayout
{
    private readonly DocumentLayout _layout;
    private readonly TextShaper _shaper;
    private readonly ManagedPdfRenderOptions _options;
    private double[] _columnX = [];
    private bool[] _covered = []; // scratch for Draw: which columns the row's cells and spans take

    // The row being drawn as a structure element, and its cells', in the order of the row's cells.
    private StructureElement? _rowElement;
    private readonly List<StructureElement> _cellElements = new(12);

    // Row spans in progress, by column: rows still to cover, and (at the span's first column) its look.
    private int[] _spanRowsLeft = [];
    private int[] _spanOrigin = [];
    private SpanInfo?[] _spanInfo = [];

    public TableLayout(DocumentLayout layout, TextShaper shaper, ManagedPdfRenderOptions options)
    {
        _layout = layout;
        _shaper = shaper;
        _options = options;
    }

    public void Render(TableNode table, TextStyle inherited)
    {
        var style = inherited.Apply(table.Style);
        var columnCount = Math.Max(table.Columns.Count, Math.Max(table.Header?.Cells.Count ?? 0, table.Rows.Count > 0 ? table.Rows[0].Cells.Count : 0));
        if (columnCount == 0)
            return;

        var page = _layout.Page;
        var box = BlockBox.From(table.Style);
        var left = page.Geometry.Left + box.MarginLeft;
        var available = Math.Max(1, page.Geometry.ContentWidth - box.MarginLeft - box.MarginRight);
        var widths = ColumnWidths(table, columnCount, available);
        var aligns = new TextAlign[columnCount];
        for (var c = 0; c < columnCount; c++)
            aligns[c] = c < table.Columns.Count ? table.Columns[c].Align ?? TextAlign.Left : TextAlign.Left;
        _columnX = new double[columnCount + 1];
        _columnX[0] = left;
        for (var c = 0; c < columnCount; c++)
            _columnX[c + 1] = _columnX[c] + widths[c];
        _spanRowsLeft = new int[columnCount];
        _spanOrigin = new int[columnCount];
        _spanInfo = new SpanInfo?[columnCount];
        _covered = new bool[columnCount];
        var tableBorder = CellBorder.Resolve(table.Style, null, null);

        // A table starts after the block spacing, like any block.
        _layout.BeforeBlock(style.FontSize * LayoutDefaults.ParagraphSpacing, box);

        // The header is measured once and kept for every page it repeats on; body rows are measured
        // into one reused row and released after drawing.
        MeasuredRow? header = null;
        if (table.Header is { } headerRow)
        {
            header = new MeasuredRow();
            Measure(headerRow, widths, aligns, style with { Weight = 700 }, tableBorder, header);
        }

        if (header is not null)
        {
            _layout.EnsureRoom(header.Height);
            Draw(header, widths, 0, header.LineCount, BeginRow(header, isHeader: true));
            EndRow();
        }

        var measured = new MeasuredRow();
        foreach (var row in table.Rows)
        {
            Measure(row, widths, aligns, style, tableBorder, measured);
            DrawBreakable(measured, widths, header, table.RepeatHeader);
            Release(measured);
        }

        if (header is not null)
            Release(header);
        _layout.AfterBlock(box);
    }

    private void Release(MeasuredRow row)
    {
        foreach (var cell in row.Cells)
            _layout.Pool.Return(cell.Lines);
        row.Cells.Clear();
        row.Continuations.Clear();
    }

    private static double[] ColumnWidths(TableNode table, int columnCount, double available)
    {
        var widths = new double[columnCount];
        var declared = 0.0;
        var free = 0;
        for (var c = 0; c < columnCount; c++)
        {
            var width = c < table.Columns.Count ? table.Columns[c].Width : null;
            if (width is { } mm && mm > 0)
            {
                widths[c] = Units.Pt(mm);
                declared += widths[c];
            }
            else
            {
                widths[c] = -1;
                free++;
            }
        }

        if (free > 0)
        {
            var share = Math.Max(0, available - declared) / free;
            for (var c = 0; c < columnCount; c++)
            {
                if (widths[c] < 0)
                    widths[c] = share;
            }
        }

        return widths;
    }

    private void Measure(TableRow row, double[] widths, TextAlign[] aligns, TextStyle style, CellBorder tableBorder, MeasuredRow measured)
    {
        var rowStyle = style.Apply(row.Style);
        var rowBackground = row.Style?.BackgroundColor is { } rowFill ? Rgb.Parse(rowFill) : (Rgb?)null;
        var rowBorder = CellBorder.Resolve(row.Style, tableBorder, null);
        var cells = measured.Cells;
        var column = 0;
        var next = 0; // the next cell of the row to place
        var spanHeight = 0.0; // the tallest content of a cell starting a row span: the row grows to hold it
        while (column < widths.Length)
        {
            if (_spanRowsLeft[column] > 0)
            {
                // A column under a row span from above: the row leaves it out; its look continues.
                if (_spanOrigin[column] == column && _spanInfo[column] is { } info)
                    measured.Continuations.Add(new Continuation(column, info, _spanRowsLeft[column] == 1));
                _spanRowsLeft[column]--;
                column++;
                continue;
            }

            if (next >= row.Cells.Count)
                break;
            var cell = row.Cells[next++];
            var span = Math.Clamp(cell.ColSpan, 1, widths.Length - column);
            var width = 0.0;
            for (var c = column; c < column + span; c++)
                width += widths[c];

            var cellStyle = rowStyle.Apply(cell.Style);
            var align = cell.Style?.TextAlign ?? aligns[column];
            var lines = _layout.ParagraphLines(cell.Content, cellStyle, Math.Max(1, width - 2 * LayoutDefaults.TableInset), new FieldContext(_layout.Page.PageNumber, null), align);
            var background = cell.Style?.BackgroundColor is { } fill ? Rgb.Parse(fill) : rowBackground;
            var border = CellBorder.Resolve(cell.Style, rowBorder, null);
            var contentHeight = 0.0;
            for (var j = 0; j < lines.Count; j++)
                contentHeight += (lines[j].Items.Count == 0 ? cellStyle.FontSize * 0.7 : lines[j].Ascent) + (j > 0 ? cellStyle.GapBefore(lines[j].Ascent) : 0);
            var rowSpan = Math.Max(1, cell.RowSpan);
            cells.Add(new MeasuredCell(column, span, width, lines, cellStyle, background, border, cell.Style?.CellVerticalAlign ?? CellVerticalAlign.Top, rowSpan, contentHeight));
            if (rowSpan > 1)
            {
                for (var c = column; c < column + span; c++)
                {
                    _spanRowsLeft[c] = rowSpan - 1;
                    _spanOrigin[c] = column;
                }

                _spanInfo[column] = new SpanInfo(width, background, border);
                spanHeight = Math.Max(spanHeight, contentHeight);
            }

            column += span;
        }

        // The row's line grid: line j is as tall as the tallest line j of any cell, with its leading; every
        // cell's line j sits on that baseline. A cell with no text still gives the row one line of its style.
        var heights = measured.LineHeights;
        heights.Clear();
        foreach (var cell in cells)
        {
            for (var j = 0; j < cell.Lines.Count; j++)
            {
                var line = cell.Lines[j];
                var ascent = line.Items.Count == 0 ? cell.Style.FontSize * 0.7 : line.Ascent;
                var lineHeight = ascent + (j > 0 ? cell.Style.GapBefore(line.Ascent) : 0);
                if (j < heights.Count)
                    heights[j] = Math.Max(heights[j], lineHeight);
                else
                    heights.Add(lineHeight);
            }
        }

        var height = 0.0;
        foreach (var h in heights)
            height += h;
        if (spanHeight > height)
        {
            // A spanning cell's content is taller than the row: the last grid line stretches to hold it.
            if (heights.Count == 0)
                heights.Add(spanHeight);
            else
                heights[^1] += spanHeight - height;
            height = spanHeight;
        }

        measured.Height = height + 2 * LayoutDefaults.TableInset;

        var notes = _layout.Page.Footnotes.Count;
        var need = 0.0;
        foreach (var cell in cells)
        {
            foreach (var line in cell.Lines)
                need += DocumentLayout.FootnoteNeed(line, ref notes);
        }

        measured.FootnoteNeed = need;
    }


    /// <summary>A cell's border, resolved property by property: its own, else the row's, else the table's, else a point of solid black.</summary>
    private readonly record struct CellBorder(double Width, BorderStyle Style, Rgb Color)
    {
        public static readonly CellBorder Default = new(LayoutDefaults.TableStroke, BorderStyle.Solid, Rgb.Black);

        public static CellBorder Resolve(NodeStyle? style, CellBorder? inherited, object? _)
        {
            var parent = inherited ?? Default;
            if (style is null)
                return parent;
            var width = style.BorderWidth is { } w && w >= 0 ? Units.Pt(w) : parent.Width;
            var borderStyle = style.BorderStyle ?? parent.Style;
            var color = style.BorderColor is { } c ? Rgb.Parse(c) : parent.Color;
            return new CellBorder(width, borderStyle, color);
        }
    }

    private readonly record struct MeasuredCell(int Column, int Span, double Width, List<Line> Lines, TextStyle Style, Rgb? Background, CellBorder Border, CellVerticalAlign VerticalAlign, int RowSpan, double ContentHeight)
    {
        /// <summary>Whether the cell runs down the rows below.</summary>
        public bool SpansDown => RowSpan > 1;
    }

    /// <summary>The look of a row span, kept for the rows it runs down.</summary>
    private sealed record SpanInfo(double Width, Rgb? Background, CellBorder Border);

    /// <summary>A row's part of a row span from above: which column it starts at, its look, whether this row closes it.</summary>
    private readonly record struct Continuation(int Column, SpanInfo Info, bool Last);

    /// <summary>One row as measured: reused from row to row, its cells' lines returned to the pool after drawing.</summary>
    private sealed class MeasuredRow
    {
        public List<MeasuredCell> Cells { get; } = new(12);

        public List<Continuation> Continuations { get; } = new(2);

        /// <summary>The height of each line of the row's grid, leading included from the second on.</summary>
        public List<double> LineHeights { get; } = new(8);

        public int LineCount => LineHeights.Count;

        public double Height { get; set; }

        /// <summary>What the foot of the page grows by for the row's footnotes, when it has any.</summary>
        public double FootnoteNeed { get; set; }

        /// <summary>The height of lines <paramref name="from" /> to <paramref name="to" />, with the top inset on the first fragment and the bottom inset on the last.</summary>
        public double FragmentHeight(int from, int to)
        {
            var height = 0.0;
            for (var j = from; j < to; j++)
                height += LineHeights[j];
            if (from == 0)
                height += LayoutDefaults.TableInset;
            if (to >= LineCount)
                height += LayoutDefaults.TableInset;
            return height;
        }

        /// <summary>How many lines from <paramref name="from" /> fit in <paramref name="available" />: the index after the last that does.</summary>
        public int LinesThatFit(int from, double available)
        {
            var to = from;
            while (to < LineCount && FragmentHeight(from, to + 1) <= available)
                to++;
            return to;
        }
    }
}
