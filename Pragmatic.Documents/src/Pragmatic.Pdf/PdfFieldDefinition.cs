namespace Pragmatic.Pdf;

/// <summary>
///     A field for <see cref="PdfDocument.AddFields(IReadOnlyList{PdfFieldDefinition}, string?)" /> to add: its name, kind, the
///     page and box its widget takes, and its first value.
/// </summary>
/// <example>
///     <code>
/// document.AddFields([
///     new PdfFieldDefinition { Name = "customer", Type = PdfFieldType.Text, Page = 1, Bounds = new PdfRectangle(72, 680, 300, 704) },
///     new PdfFieldDefinition { Name = "tier", Type = PdfFieldType.ComboBox, Page = 1, Bounds = new PdfRectangle(72, 640, 200, 664), Options = ["Basic", "Pro"], Value = "Pro" },
///     new PdfFieldDefinition { Name = "signature", Type = PdfFieldType.Signature, Page = 1, Bounds = new PdfRectangle(300, 100, 500, 160) },
/// ]);
///     </code>
/// </example>
public sealed record PdfFieldDefinition
{
    /// <summary>The full name, unique in the document. Dots are kept as part of the name, not read as a path.</summary>
    public required string Name { get; init; }

    /// <summary>The kind: text, check box, radio group, combo box, list box, push button or signature.</summary>
    public required PdfFieldType Type { get; init; }

    /// <summary>The page the widget goes on, from 1; a radio group's buttons all go on it.</summary>
    public required int Page { get; init; }

    /// <summary>The widget's box, in the page's points. A radio group leaves it unset and gives its buttons' boxes in <see cref="Buttons" />.</summary>
    public PdfRectangle Bounds { get; init; }

    /// <summary>
    ///     The first value: the text of a text field, one of <see cref="Options" /> for a choice or a radio group, <c>Yes</c> (or
    ///     the on-state) to check a box. Null leaves the field empty.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>
    ///     The choices of a combo or list box, at least one; for a check box, its on-state name alone (<c>Yes</c> when empty);
    ///     for a radio group, the export value of each button, in the order of <see cref="Buttons" />, each once.
    /// </summary>
    public IReadOnlyList<string> Options { get; init; } = [];

    /// <summary>The boxes of a radio group's buttons, one for each of <see cref="Options" />, at least two; empty for the other kinds.</summary>
    public IReadOnlyList<PdfRectangle> Buttons { get; init; } = [];

    /// <summary>The most characters a text field takes; 0 for no limit.</summary>
    public int MaxLength { get; init; }

    /// <summary>Whether a single-line text field shows its characters in <see cref="MaxLength" /> equal cells, which it then needs.</summary>
    public bool Comb { get; init; }

    /// <summary>Whether a single-line text field is for a password, shown as asterisks.</summary>
    public bool Password { get; init; }

    /// <summary>Whether a text field holds rich text; its rich value is written from the plain value, a paragraph a line.</summary>
    public bool RichText { get; init; }

    /// <summary>Whether a text field takes several lines; the text then wraps at the box's width.</summary>
    public bool Multiline { get; init; }

    /// <summary>The text size in points; 0 sizes the text to the box.</summary>
    public double FontSize { get; init; }

    /// <summary>Whether a viewer lets a person change the value.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Whether the form wants a value before it is submitted.</summary>
    public bool Required { get; init; }

    /// <summary>The tooltip, which screen readers also announce.</summary>
    public string? Tooltip { get; init; }
}
