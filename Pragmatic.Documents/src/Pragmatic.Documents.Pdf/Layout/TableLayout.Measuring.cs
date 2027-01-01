using Pragmatic.Documents.Model;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>A table's height before it is drawn, for the pagination rules that must know it: keep together, keep with next.</summary>
internal sealed partial class TableLayout
{
    /// <summary>
    ///     The height the table takes, its header and the first <paramref name="rows" /> rows (all of them when null), measured as
    ///     <see cref="Render" /> would and drawn nowhere. The row-span state it uses is reset by the next <see cref="Render" />.
    /// </summary>
    public double Measure(TableNode table, TextStyle inherited, int? rows = null)
    {
        var style = inherited.Apply(table.Style);
        var columnCount = Math.Max(table.Columns.Count, Math.Max(table.Header?.Cells.Count ?? 0, table.Rows.Count > 0 ? table.Rows[0].Cells.Count : 0));
        if (columnCount == 0)
            return 0;

        var box = BlockBox.From(table.Style);
        var available = Math.Max(1, _layout.Page.Geometry.ContentWidth - box.MarginLeft - box.MarginRight);
        var widths = ColumnWidths(table, columnCount, available);
        var aligns = new TextAlign[columnCount];
        for (var c = 0; c < columnCount; c++)
            aligns[c] = c < table.Columns.Count ? table.Columns[c].Align ?? TextAlign.Left : TextAlign.Left;
        _spanRowsLeft = new int[columnCount];
        _spanOrigin = new int[columnCount];
        _spanInfo = new SpanInfo?[columnCount];
        var tableBorder = CellBorder.Resolve(table.Style, null, null);

        var height = 0.0;
        var measured = new MeasuredRow();
        if (table.Header is { } header)
        {
            Measure(header, widths, aligns, style with { Weight = 700 }, tableBorder, measured);
            height += measured.Height;
            Release(measured);
        }

        var count = Math.Min(rows ?? table.Rows.Count, table.Rows.Count);
        for (var r = 0; r < count; r++)
        {
            Measure(table.Rows[r], widths, aligns, style, tableBorder, measured);
            height += measured.Height;
            Release(measured);
        }

        return height;
    }
}
