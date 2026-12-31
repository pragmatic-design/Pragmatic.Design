namespace Pragmatic.Pdf;

/// <summary>The format of a font program embedded in a document (ISO 32000-1 §9.9, Table 126), as its stream declares it.</summary>
public enum PdfFontProgramFormat
{
    /// <summary>A Type 1 program, <c>/FontFile</c>: cleartext and encrypted portions, as a PFA or PFB file holds them.</summary>
    Type1,

    /// <summary>A TrueType program, <c>/FontFile2</c>: an <c>sfnt</c> file, often a subset with only the tables a PDF needs.</summary>
    TrueType,

    /// <summary>A bare CFF program, <c>/FontFile3</c> with <c>/Subtype /Type1C</c>.</summary>
    Cff,

    /// <summary>A CID-keyed CFF program, <c>/FontFile3</c> with <c>/Subtype /CIDFontType0C</c>.</summary>
    CidCff,

    /// <summary>An OpenType program, <c>/FontFile3</c> with <c>/Subtype /OpenType</c>: an <c>sfnt</c> file with TrueType or CFF outlines.</summary>
    OpenType,
}
