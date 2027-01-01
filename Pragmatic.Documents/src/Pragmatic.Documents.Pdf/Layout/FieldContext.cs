namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     What the page fields resolve to where they are laid out: the page, and its number in its section, are known; the
///     totals are null while the body is laid out, and known when headers and footers are painted at the end.
/// </summary>
internal readonly record struct FieldContext(int Page, int? NumPages, int SectionPage, int? SectionPages);
