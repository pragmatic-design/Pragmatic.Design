namespace Pragmatic.Pdf;

/// <summary>
///     A Factur-X (ZUGFeRD 2) invoice: the PDF/A-3 file a person reads, with the invoice's CII XML attached for a program,
///     the relationship declared, and the <c>fx</c> XMP schema naming the profile. The XML is the caller's: it is embedded
///     as given, after its guideline identifier is checked against <see cref="Profile" />.
/// </summary>
public sealed record PdfFacturX
{
    /// <summary>The invoice as Cross Industry Invoice XML (UN/CEFACT D16B), UTF-8.</summary>
    public required byte[] Xml { get; init; }

    /// <summary>The profile the XML follows, which its guideline identifier must name.</summary>
    public required PdfFacturXProfile Profile { get; init; }

    /// <summary>
    ///     The relationship of the XML to the document: <see cref="PdfAttachmentRelationship.Alternative" /> for an invoice,
    ///     <see cref="PdfAttachmentRelationship.Data" /> for MINIMUM and BASIC WL, which are not one, when null.
    /// </summary>
    public PdfAttachmentRelationship? Relationship { get; init; }
}
