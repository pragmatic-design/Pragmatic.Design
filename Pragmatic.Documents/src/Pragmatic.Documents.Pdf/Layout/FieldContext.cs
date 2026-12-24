namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What a <c>Page</c> or <c>NumPages</c> field resolves to where it is laid out.</summary>
internal readonly record struct FieldContext(int Page, int? NumPages);
