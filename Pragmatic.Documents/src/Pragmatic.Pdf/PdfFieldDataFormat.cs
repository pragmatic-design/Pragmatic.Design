namespace Pragmatic.Pdf;

/// <summary>The files a form's values are exported to and imported from, apart from the document.</summary>
public enum PdfFieldDataFormat
{
    /// <summary>Forms Data Format (ISO 32000-1 §12.7.8): PDF syntax, the fields under <c>/FDF /Fields</c>.</summary>
    Fdf,

    /// <summary>XML Forms Data Format (ISO 19444-1): the fields as nested <c>field</c> elements of an <c>xfdf</c> document.</summary>
    Xfdf,
}
