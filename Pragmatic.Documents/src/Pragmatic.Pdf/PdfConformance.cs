namespace Pragmatic.Pdf;

/// <summary>
///     The archival profile (ISO 19005) a rendered file conforms to. Either profile adds an sRGB output intent, the
///     <c>pdfaid</c> schema in the XMP packet (kept equal to the information dictionary), a CIDSet in every font subset, and
///     printable annotations. Under either, a CMYK image is refused, since the output intent is sRGB, and so is encryption.
/// </summary>
public enum PdfConformance
{
    /// <summary>No archival profile.</summary>
    None,

    /// <summary>PDF/A-2b: the appearance preserved. No embedded files.</summary>
    PdfA2b,

    /// <summary>PDF/A-3b: PDF/A-2b with embedded files of any type, each stating its relationship to the document.</summary>
    PdfA3b,
}
