namespace Pragmatic.Pdf;

/// <summary>
///     Computes a calculated field again, called by
///     <see cref="PdfDocument.FillFields(IReadOnlyDictionary{string, string?}, string?, PdfFieldCalculator?)" /> for each field in
///     the form's calculation order (<c>/CO</c>), after the values given are set. The library runs no script: the field's
///     calculate action is in <see cref="PdfFormField.Actions" /> for the caller to read.
/// </summary>
/// <param name="field">The calculated field, with its value before this call.</param>
/// <param name="values">The value of every field by full name, the fill and the calculations before this one applied.</param>
/// <returns>The field's new value: the one it has to leave it, null to clear it.</returns>
public delegate string? PdfFieldCalculator(PdfFormField field, IReadOnlyDictionary<string, string?> values);
