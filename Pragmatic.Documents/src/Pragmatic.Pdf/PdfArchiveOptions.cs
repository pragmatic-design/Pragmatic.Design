namespace Pragmatic.Pdf;

/// <summary>How <see cref="PdfDocument.ConvertToPdfA2b(PdfArchiveOptions?)" /> makes an existing file a PDF/A-2b one.</summary>
public sealed record PdfArchiveOptions
{
    /// <summary>
    ///     The output intent the file is written with, when it has no PDF/A one: null for sRGB, which a file painting in
    ///     DeviceCMYK cannot take; a CMYK profile for a file painting in CMYK, which then cannot paint in DeviceRGB. An intent the
    ///     file already has is kept.
    /// </summary>
    public PdfOutputIntent? OutputIntent { get; init; }

    /// <summary>The modification date written to the information dictionary and the XMP; null for the current time.</summary>
    public DateTimeOffset? Now { get; init; }
}
