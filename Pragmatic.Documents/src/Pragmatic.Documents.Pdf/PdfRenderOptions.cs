using System.Globalization;
using Pragmatic.Pdf.Writing;

namespace Pragmatic.Documents.Pdf;

/// <summary>
/// Options for PDF rendering: fonts, images, the clock and culture fields use, how streams are compressed.
/// </summary>
/// <remarks>
/// There is no memory option: the renderer writes each page to the output as it closes, so what it holds grows
/// with the current page and the fonts' glyph sets, not with the document.
/// </remarks>
public sealed record PdfRenderOptions
{
    /// <summary>
    /// Font files (TrueType or OpenType bytes) a document can name by family, in addition to the machine's fonts
    /// and the packaged Noto Sans. A family given here is found before a machine font of the same name.
    /// </summary>
    /// <remarks>A file that is not a font the renderer can read fails the render with a <see cref="PdfRenderException" />.</remarks>
    public IReadOnlyList<byte[]>? CustomFonts { get; init; }

    /// <summary>
    /// Maximum image dimension (width or height) in pixels before auto-downscale.
    /// 0 = no limit. A larger image is decoded, resampled to fit and re-encoded before embedding: a JPEG at
    /// <see cref="ImageQuality" />, a PNG losslessly.
    /// </summary>
    public int MaxImageDimension { get; init; }

    /// <summary>
    /// JPEG quality (1-100) of an image re-encoded because of <see cref="MaxImageDimension"/>. Default: 85.
    /// </summary>
    public byte ImageQuality { get; init; } = 85;

    /// <summary>
    /// The moment <c>Date</c> and <c>Time</c> fields show; the current time when null. Fix it for a file whose
    /// bytes do not change from one render to the next.
    /// </summary>
    public DateTimeOffset? Now { get; init; }

    /// <summary>The culture <c>Date</c>, <c>Time</c> and page fields are formatted in; invariant when null.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>How content, font and image streams are compressed. Default: <see cref="PdfCompression.Flate" />.</summary>
    public PdfCompression Compression { get; init; } = PdfCompression.Flate;

    /// <summary>
    /// True to resolve every family through the packaged Noto Sans before the machine's fonts, so every machine
    /// renders the same bytes. False, the default, renders with the machine's fonts and falls back to the
    /// packaged ones only where the machine has none of the families asked for.
    /// </summary>
    public bool PreferPackagedFonts { get; init; }

    /// <summary>
    /// Encrypt the file with AES-256 under the passwords given, with the permissions the user password allows; null, the
    /// default, for a file anyone opens.
    /// </summary>
    /// <remarks>An encryption with an empty owner password fails the render with an <see cref="ArgumentException" />.</remarks>
    public Pragmatic.Pdf.PdfEncryption? Encryption { get; init; }

    /// <summary>
    /// The archival profile the file conforms to. Default: <see cref="Pragmatic.Pdf.PdfConformance.None" />.
    /// </summary>
    /// <remarks>
    /// Under PDF/A a CMYK image or colour and a spot colour fail the render with a <see cref="PdfRenderException" />, since
    /// the output intent is sRGB; so does an <see cref="Encryption" />, and attachments under PDF/A-1b and PDF/A-2, which
    /// allow none. PDF/A-1b refuses transparency as well: a watermark with an opacity below 1, an image with an alpha
    /// channel. PDF/X-4 needs an <see cref="OutputIntent" /> and a document title, and refuses encryption and attachments.
    /// </remarks>
    public Pragmatic.Pdf.PdfConformance Conformance { get; init; }

    /// <summary>
    /// The printing condition a PDF/X-4 file is made for: its CMYK profile and name. Required under
    /// <see cref="Pragmatic.Pdf.PdfConformance.PdfX4" />, refused under any other conformance, whose output intent, when it
    /// has one, is sRGB.
    /// </summary>
    public Pragmatic.Pdf.PdfOutputIntent? OutputIntent { get; init; }

    /// <summary>
    /// A Factur-X (ZUGFeRD 2) invoice: its XML is attached as <c>factur-x.xml</c> (<c>xrechnung.xml</c> for XRechnung) and
    /// declared in the XMP metadata. Needs <see cref="Pragmatic.Pdf.PdfConformance.PdfA3b" />, <c>PdfA3u</c> or
    /// <c>PdfA3a</c>; an XML whose guideline identifier is not the profile's fails the render.
    /// </summary>
    public Pragmatic.Pdf.PdfFacturX? FacturX { get; init; }

    /// <summary>
    /// Files embedded in the document and associated with it, such as an invoice's XML for Factur-X. A file with no
    /// <see cref="Pragmatic.Pdf.PdfAttachment.Modified" /> date takes <see cref="Now" />.
    /// </summary>
    /// <remarks>An attachment with no name or no MIME type fails the render with a <see cref="PdfRenderException" />.</remarks>
    public IReadOnlyList<Pragmatic.Pdf.PdfAttachment> Attachments { get; init; } = [];

    /// <summary>Default options (no custom fonts, no image limits).</summary>
    public static PdfRenderOptions Default { get; } = new();
}
