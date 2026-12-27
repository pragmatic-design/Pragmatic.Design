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

    /// <summary>The kind: text, check box, combo box, list box, push button or signature. Radio groups are not added.</summary>
    public required PdfFieldType Type { get; init; }

    /// <summary>The page the widget goes on, from 1.</summary>
    public required int Page { get; init; }

    /// <summary>The widget's box, in the page's points.</summary>
    public required PdfRectangle Bounds { get; init; }

    /// <summary>
    ///     The first value: the text of a text field, one of <see cref="Options" /> for a choice, <c>Yes</c> (or the on-state) to
    ///     check a box. Null leaves the field empty.
    /// </summary>
    public string? Value { get; init; }

    /// <summary>The choices of a combo or list box, at least one; for a check box, its on-state name alone (<c>Yes</c> when empty).</summary>
    public IReadOnlyList<string> Options { get; init; } = [];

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
