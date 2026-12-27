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
    ///     the field is empty or off.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>The choices of a combo or list box; the on-states of a check box or radio group. Empty for the other kinds.</summary>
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
}
