namespace Pragmatic.Pdf;

/// <summary>
///     How <see cref="PdfDocument.Save(PdfSaveOptions?)" /> rewrites a file. A rewrite always keeps only what the document
///     reaches, so earlier updates, replaced objects and removed annotations go; these options say what else it does.
/// </summary>
public sealed record PdfSaveOptions
{
    /// <summary>Compress the streams written uncompressed. A stream with a filter of its own, such as a JPEG, is left as it is.</summary>
    public bool RecompressStreams { get; init; } = true;

    /// <summary>Write identical streams once: the same font or image embedded by each file a document was merged from.</summary>
    public bool DeduplicateStreams { get; init; } = true;

    /// <summary>Leave out the document information and the XMP metadata.</summary>
    public bool StripMetadata { get; init; }

    /// <summary>
    ///     Encrypt the file written with passwords, under a new key. An encrypted document is written encrypted only when this
    ///     or <see cref="CertificateEncryption" /> is given: a rewrite does not carry the old key over, since its passwords are
    ///     not all known.
    /// </summary>
    public PdfEncryption? Encryption { get; init; }

    /// <summary>Encrypt the file written for certificates, under a new key. Not together with <see cref="Encryption" />.</summary>
    public PdfCertificateEncryption? CertificateEncryption { get; init; }

    /// <summary>
    ///     Write an encrypted document without encryption. Saving an encrypted document with neither this nor an encryption is
    ///     refused, so a plain copy is never written by accident; <see cref="PdfDocument.SaveIncremental()" /> keeps the
    ///     encryption the file has. Allowed only when <see cref="PdfDocument.CanRemoveEncryption" /> is true, and so is
    ///     writing an encrypted document under a new key.
    /// </summary>
    public bool RemoveEncryption { get; init; }
}
