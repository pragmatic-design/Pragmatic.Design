using System.Globalization;
using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>What the layout is told beyond the document: the clock and culture its fields use, how streams are compressed, which fonts to use, how images are embedded.</summary>
internal sealed record ManagedPdfRenderOptions
{
    public static readonly ManagedPdfRenderOptions Default = new();

    /// <summary>The moment <c>Date</c> and <c>Time</c> fields show; the current time when null.</summary>
    public DateTimeOffset? Now { get; init; }

    /// <summary>The culture fields are formatted in; invariant when null.</summary>
    public CultureInfo? Culture { get; init; }

    public PdfCompression Compression { get; init; } = PdfCompression.Flate;

    /// <summary>The fonts to resolve families against; the machine's fonts and the packaged ones when null.</summary>
    public SystemFontCollection? Fonts { get; init; }

    /// <summary>True to resolve families through the packaged fonts before the machine's.</summary>
    public bool PreferPackagedFonts { get; init; }

    /// <summary>The longest side an embedded image may have, in pixels; 0 embeds images at their own size.</summary>
    public int MaxImageDimension { get; init; }

    /// <summary>The JPEG quality (1–100) of images re-encoded because of <see cref="MaxImageDimension" />.</summary>
    public byte ImageQuality { get; init; } = 85;

    /// <summary>The encryption of the file written; null for none.</summary>
    public Pragmatic.Pdf.PdfEncryption? Encryption { get; init; }

    /// <summary>The archival profile the file conforms to.</summary>
    public Pragmatic.Pdf.PdfConformance Conformance { get; init; }

    /// <summary>The files embedded in the document, the Factur-X invoice's XML among them.</summary>
    public IReadOnlyList<Pragmatic.Pdf.PdfAttachment> Attachments { get; init; } = [];

    /// <summary>The printing condition of a PDF/X file; null otherwise.</summary>
    public Pragmatic.Pdf.PdfOutputIntent? OutputIntent { get; init; }

    /// <summary>The Factur-X profile the XMP metadata declares, with the attached XML's name; null when the file is not an invoice.</summary>
    public (Pragmatic.Pdf.PdfFacturXProfile Profile, string FileName)? FacturX { get; init; }
}
