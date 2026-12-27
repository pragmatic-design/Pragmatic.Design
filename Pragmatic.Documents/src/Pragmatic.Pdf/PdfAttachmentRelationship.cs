namespace Pragmatic.Pdf;

/// <summary>How an embedded file relates to the document: the <c>/AFRelationship</c> key of ISO 32000-2 §14.13, which PDF/A-3 requires.</summary>
public enum PdfAttachmentRelationship
{
    /// <summary>No relationship stated: the key is left out.</summary>
    Unspecified,

    /// <summary>The original source of the document, such as the spreadsheet a report was made from.</summary>
    Source,

    /// <summary>The data the document shows, such as an invoice's XML in Factur-X and ZUGFeRD.</summary>
    Data,

    /// <summary>Another representation of the same content.</summary>
    Alternative,

    /// <summary>Something the document refers to and does not need to be read.</summary>
    Supplement,
}
