namespace Pragmatic.Pdf;

/// <summary>The kinds of annotation <see cref="PdfDocument.AddAnnotations" /> adds (ISO 32000-1 §12.5.6).</summary>
public enum PdfAnnotationKind
{
    /// <summary>A sticky note: an icon that opens a pop-up with the text.</summary>
    Note,

    /// <summary>A highlight over the rectangle, as a highlighter pen marks text.</summary>
    Highlight,

    /// <summary>A rectangle outlined on the page.</summary>
    Rectangle,

    /// <summary>A link over the rectangle, to a web address or to a page of the document.</summary>
    Link,
}
