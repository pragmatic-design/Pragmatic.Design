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
    ///     Write an encrypted document without its encryption. A rewrite cannot encrypt yet, so saving an encrypted document is
    ///     refused unless this says the plain copy is wanted; <see cref="PdfDocument.SaveIncremental()" /> keeps the encryption.
    /// </summary>
    public bool RemoveEncryption { get; init; }
}
