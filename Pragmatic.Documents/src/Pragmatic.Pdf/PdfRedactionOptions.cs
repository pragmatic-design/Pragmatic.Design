namespace Pragmatic.Pdf;

/// <summary>
///     What <see cref="PdfDocument.ApplyRedactions" /> removes besides the content under the areas. The document is always
///     written again as a new file, so earlier incremental updates, which would keep the old content, never survive.
/// </summary>
public sealed record PdfRedactionOptions
{
    /// <summary>Remove the document information, the XMP metadata, and the metadata and private data of the pages.</summary>
    public bool RemoveMetadata { get; init; }

    /// <summary>Remove document-level JavaScript and every JavaScript action: on opening, on pages, on annotations and fields.</summary>
    public bool RemoveJavaScript { get; init; }

    /// <summary>Remove embedded files: the document's attachments and file attachment annotations.</summary>
    public bool RemoveAttachments { get; init; }

    /// <summary>
    ///     Remove the content of optional content (layers) hidden when the document opens, and annotations in such layers, on
    ///     every page: a hidden layer is drawn by nothing, and still read by any tool.
    /// </summary>
    public bool RemoveHiddenLayers { get; init; }
}
