namespace Pragmatic.Pdf;

/// <summary>
///     The standard a rendered file conforms to. Every rendered file is tagged (ISO 32000-1 §14.8) whatever the conformance.
/// </summary>
/// <remarks>
///     <para>
///         The PDF/A profiles (ISO 19005) add an sRGB output intent, the <c>pdfaid</c> schema in the XMP packet (kept equal to
///         the information dictionary), a CIDSet in every font subset, and printable annotations. Under any of them a CMYK image
///         is refused, since the output intent is sRGB, and so is encryption. Level b preserves the appearance; level u adds a
///         Unicode value for every character, which the engine writes for every font; level a adds the structure tree. A
///         CMYK or spot colour is refused under PDF/A for the same reason as a CMYK image.
///     </para>
///     <para>
///         PDF/UA-1 (ISO 14289-1) adds the <c>pdfuaid</c> schema, and refuses a document without a title, without a language, or
///         with an image that has no alternative text, naming the image.
///     </para>
/// </remarks>
public enum PdfConformance
{
    /// <summary>No standard beyond tagged PDF.</summary>
    None,

    /// <summary>PDF/A-2b: the appearance preserved. No embedded files.</summary>
    PdfA2b,

    /// <summary>PDF/A-3b: PDF/A-2b with embedded files of any type, each stating its relationship to the document.</summary>
    PdfA3b,

    /// <summary>PDF/A-2u: PDF/A-2b with every character mapped to Unicode.</summary>
    PdfA2u,

    /// <summary>PDF/A-3u: PDF/A-3b with every character mapped to Unicode.</summary>
    PdfA3u,

    /// <summary>PDF/A-2a: PDF/A-2u with the logical structure of the document.</summary>
    PdfA2a,

    /// <summary>PDF/A-3a: PDF/A-3u with the logical structure of the document.</summary>
    PdfA3a,

    /// <summary>PDF/UA-1: tagged for assistive technology, with a title, a language and alternative text for every image.</summary>
    PdfUA1,

    /// <summary>
    ///     PDF/A-1b: the appearance preserved in a PDF 1.4 file. No transparency (an opacity below 1, an image with an alpha
    ///     channel), no embedded files, no object streams.
    /// </summary>
    PdfA1b,

    /// <summary>PDF/A-4 (ISO 19005-4): the appearance preserved in a PDF 2.0 file; embedded files allowed.</summary>
    PdfA4,

    /// <summary>
    ///     PDF/X-4 (ISO 15930-7): a file for print, read against the CMYK output intent the options give. RGB is written as
    ///     ICC-based sRGB, every page has a trim box, and the file needs a title. No encryption, no embedded files.
    /// </summary>
    PdfX4,
}
