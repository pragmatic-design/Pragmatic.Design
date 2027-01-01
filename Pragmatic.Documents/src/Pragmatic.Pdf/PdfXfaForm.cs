namespace Pragmatic.Pdf;

/// <summary>
///     The XFA form a document carries besides, or in place of, its AcroForm (<c>/AcroForm /XFA</c>). Readers without an XFA
///     processor, this library among them, show the AcroForm fields; Acrobat shows the XFA form and its data. This library
///     reads the packets and never lays out an XFA form. A document with no XFA form gives one with no packets.
/// </summary>
public sealed record PdfXfaForm
{
    /// <summary>
    ///     Whether the form is dynamic (<c>/NeedsRendering true</c>): only an XFA processor can lay it out, and the pages the file
    ///     holds are what a reader without one shows, often a message asking for one.
    /// </summary>
    public required bool Dynamic { get; init; }

    /// <summary>Whether the document has AcroForm fields a reader without an XFA processor can show and fill.</summary>
    public required bool HasAcroFormFallback { get; init; }

    /// <summary>The names of the XML packets, in the file's order: <c>template</c>, <c>datasets</c>, <c>config</c>, …</summary>
    public required IReadOnlyList<string> Packets { get; init; }

    /// <summary>The <c>datasets</c> packet, the form's data as XML; null when the form has none.</summary>
    public string? Datasets { get; init; }
}
