using System.Buffers;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>
///     A table cell's attributes (ISO 32000-1 §14.8.5.7, Table 344), owned by the Table layout: the scope of a header cell, and
///     the rows and columns a cell spans when more than one. The default writes nothing.
/// </summary>
internal readonly record struct TableAttributes(TableScope Scope, int RowSpan, int ColumnSpan)
{
    public void Write(IBufferWriter<byte> output)
    {
        if (Scope == TableScope.None && RowSpan <= 1 && ColumnSpan <= 1)
            return;
        output.Write(" /A <</O /Table"u8);
        if (Scope == TableScope.Column)
            output.Write(" /Scope /Column"u8);
        else if (Scope == TableScope.Row)
            output.Write(" /Scope /Row"u8);
        if (RowSpan > 1)
        {
            output.Write(" /RowSpan "u8);
            PdfNumber.WriteNumber(output, RowSpan);
        }

        if (ColumnSpan > 1)
        {
            output.Write(" /ColSpan "u8);
            PdfNumber.WriteNumber(output, ColumnSpan);
        }

        output.Write(">>"u8);
    }
}
