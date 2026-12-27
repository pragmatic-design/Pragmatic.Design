namespace Pragmatic.Pdf;

/// <summary>A bound of <see cref="PdfReadLimits" />: the one a file went past, in a <see cref="PdfOpenError" />.</summary>
public enum PdfReadLimit
{
    /// <summary><see cref="PdfReadLimits.MaxFileSize" />: the file, or the stream it is read from, is larger.</summary>
    FileSize,

    /// <summary><see cref="PdfReadLimits.MaxObjectDepth" />: arrays and dictionaries nested deeper.</summary>
    ObjectDepth,

    /// <summary><see cref="PdfReadLimits.MaxStreamLength" />: one stream's data, as the file holds it, is longer.</summary>
    StreamLength,

    /// <summary><see cref="PdfReadLimits.MaxDecodedLength" />: one stream decodes to more bytes.</summary>
    DecodedLength,

    /// <summary><see cref="PdfReadLimits.MaxPageCount" />: the page tree holds more pages.</summary>
    PageCount,

    /// <summary><see cref="PdfReadLimits.Timeout" />: the operation took longer.</summary>
    Time,
}
