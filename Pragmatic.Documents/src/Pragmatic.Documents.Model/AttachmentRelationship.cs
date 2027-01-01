namespace Pragmatic.Documents.Model;

/// <summary>How an attached file relates to the document: the <c>/AFRelationship</c> of ISO 32000-2 §14.13, which PDF/A-3 requires.</summary>
public enum AttachmentRelationship
{
    /// <summary>No relationship stated.</summary>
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
