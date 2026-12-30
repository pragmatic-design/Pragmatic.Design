namespace Pragmatic.Documents.Pdf.Layout.Tagging;

/// <summary>Which cells a header cell (TH) heads: the cells below it, or beside it.</summary>
internal enum TableScope
{
    None,
    Column,
    Row,
}
