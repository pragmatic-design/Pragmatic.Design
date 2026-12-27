using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>How and where <see cref="PdfDocument.Sign" /> signs a document.</summary>
public sealed record PdfSignatureOptions
{
    /// <summary>The signature field to fill: an empty one the form already has by this name, or a new one.</summary>
    public string FieldName { get; init; } = "Signature1";

    /// <summary>The page of a new field's widget, from 1. Ignored when the field exists.</summary>
    public int Page { get; init; } = 1;

    /// <summary>
    ///     Where a new field's signature is shown, in page points; null for an invisible signature. A field that exists is
    ///     shown where its widget is, when the widget has an area.
    /// </summary>
    public PdfRectangle? Bounds { get; init; }

    /// <summary>Why the document is signed, as a viewer shows it.</summary>
    public string? Reason { get; init; }

    /// <summary>Where it is signed.</summary>
    public string? Location { get; init; }

    /// <summary>How to reach the signer.</summary>
    public string? ContactInfo { get; init; }

    /// <summary>The signer's name as written in the signature; the certificate's common name when null.</summary>
    public string? SignerName { get; init; }

    /// <summary>The signing time written in the signature dictionary, and for <see cref="PdfSignatureFormat.Pkcs7" /> in the signed attributes; now when null.</summary>
    public DateTimeOffset? SigningTime { get; init; }

    /// <summary>The kind of signature. Default: <see cref="PdfSignatureFormat.Pades" />.</summary>
    public PdfSignatureFormat Format { get; init; } = PdfSignatureFormat.Pades;

    /// <summary>Certificates written with the signer's, its issuers up to the root, for a validator that builds the chain from the file.</summary>
    public IReadOnlyList<X509Certificate2> Chain { get; init; } = [];

    /// <summary>The lines of a visible signature, separated by line feeds; the signer, the time and the reason when null.</summary>
    public string? AppearanceText { get; init; }

    /// <summary>
    ///     The font family of a visible signature's text, looked up among the machine's fonts; null, or a family the machine
    ///     lacks, for the packaged Noto Sans.
    /// </summary>
    public string? FontFamily { get; init; }

    /// <summary>
    ///     A time-stamping authority: the signature value is time-stamped and the token written with it, which makes a PAdES-T
    ///     signature. None by default.
    /// </summary>
    public IPdfTimestampAuthority? Timestamp { get; init; }

    /// <summary>
    ///     The bytes kept for the time-stamp token, whose size is known only once it is issued. The default, 8 KB, holds the
    ///     usual token with its authority's certificate; one larger fails the signing with
    ///     <see cref="PdfSignatureFailure.TimestampFailed" />.
    /// </summary>
    public int TimestampRoom { get; init; } = 8 * 1024;
}
