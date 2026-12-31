using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     What <see cref="PdfDocument.ReadSignatures(PdfTrustOptions)" /> judges trust by: the roots, the certificates that may
///     link a signer to them, and the revocation data. The file's DSS counts as given. No certificate is fetched; revocation
///     data is fetched only from <see cref="RevocationSource" />, for a certificate that nothing given speaks for.
/// </summary>
public sealed record PdfTrustOptions
{
    /// <summary>The roots to trust; the machine's trusted roots when empty.</summary>
    public IReadOnlyList<X509Certificate2> TrustedRoots { get; init; } = [];

    /// <summary>Intermediate certificates to build chains with, besides those the signatures carry.</summary>
    public IReadOnlyList<X509Certificate2> Intermediates { get; init; } = [];

    /// <summary>Certificate revocation lists (RFC 5280), DER. Each counts only when signed by the issuer of the certificate it speaks for.</summary>
    public IReadOnlyList<byte[]> Crls { get; init; } = [];

    /// <summary>
    ///     OCSP responses (RFC 6960), DER. Each counts only when signed by the certificate's issuer, or by a responder the issuer
    ///     certified for OCSP signing.
    /// </summary>
    public IReadOnlyList<byte[]> OcspResponses { get; init; } = [];

    /// <summary>The time a signature without a trusted time-stamp is judged at; now when null.</summary>
    public DateTimeOffset? Now { get; init; }

    /// <summary>
    ///     Where to fetch revocation data a certificate still lacks after the options and the file's validation data (its DSS)
    ///     have been read: its OCSP responder, then its distribution points. Null fetches nothing.
    /// </summary>
    public IPdfRevocationSource? RevocationSource { get; init; }
}
