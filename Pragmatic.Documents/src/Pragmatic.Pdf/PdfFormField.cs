namespace Pragmatic.Pdf;

/// <summary>
///     A field of a document's interactive form, as <see cref="PdfDocument.ReadFields" /> reads it: its full name, kind and
///     value, and where its first widget sits. A field shown in several places (a radio group, a name repeated on every page)
///     is one field.
/// </summary>
public sealed record PdfFormField
{
    /// <summary>The full name: the partial names from the root of the field tree down, joined by dots, as in <c>address.city</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The kind of field.</summary>
    public required PdfFieldType Type { get; init; }

    /// <summary>
    ///     The value as text: what a text or choice field holds, the on-state of a check box or radio group that is on; null when
    ///     the field is empty or off. A button whose field lists export values (<c>/Opt</c>) gives the export value of the button
    ///     that is on. A formatted field gives its value as held, not as shown.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>
    ///     The choices of a combo or list box; the on-states of a check box or radio group, or their export values when the field
    ///     lists them, each once. Empty for the other kinds.
    /// </summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>The page the first widget is on, from 1; 0 when no page shows the field.</summary>
    public int Page { get; init; }

    /// <summary>Where the first widget is, in the page's points; null when the field has no widget.</summary>
    public PdfRectangle? Bounds { get; init; }

    /// <summary>Whether a viewer lets a person change the value. Filling does not ask: the document's author may.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Whether the form wants a value before it is submitted.</summary>
    public bool Required { get; init; }

    /// <summary>Whether a text field takes several lines.</summary>
    public bool Multiline { get; init; }

    /// <summary>The most characters a text field takes (<c>/MaxLen</c>); 0 when it sets no limit.</summary>
    public int MaxLength { get; init; }

    /// <summary>Whether a text field shows its characters in <see cref="MaxLength" /> equal cells, one each, as on a paper form.</summary>
    public bool Comb { get; init; }

    /// <summary>Whether a text field is for a password: its appearance shows an asterisk for each character.</summary>
    public bool Password { get; init; }

    /// <summary>
    ///     Whether a text field holds rich text. Its appearance is drawn from the plain <see cref="Value" />: the styling in
    ///     <see cref="RichValue" /> is kept in the file and not drawn.
    /// </summary>
    public bool RichText { get; init; }

    /// <summary>The rich text of a rich-text field (<c>/RV</c>), an XHTML body; null when it has none.</summary>
    public string? RichValue { get; init; }

    /// <summary>How the field shows its value, when its format action is one this library recognises; null otherwise.</summary>
    public PdfFieldFormat? Format { get; init; }

    /// <summary>The least value the field's validation (<c>AFRange_Validate</c>) accepts; null when it sets none.</summary>
    public double? Minimum { get; init; }

    /// <summary>The greatest value the field's validation (<c>AFRange_Validate</c>) accepts; null when it sets none.</summary>
    public double? Maximum { get; init; }

    /// <summary>The field's place in the form's calculation order (<c>/CO</c>), from 0; null when the field is not calculated.</summary>
    public int? CalculationOrder { get; init; }

    /// <summary>The actions of the field and its widgets, the field's first; none when it has none.</summary>
    public IReadOnlyList<PdfFieldAction> Actions { get; init; } = [];
}
