using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     What <see cref="PdfDocument.AddValidationData(PdfValidationDataOptions?)" /> stores for each signature: the certificates
///     of its chain and the revocation data for each of them, taken from here, from the file's own validation data, and, with a
///     <see cref="Source" />, fetched from the endpoints each certificate names.
/// </summary>
public sealed record PdfValidationDataOptions
{
    /// <summary>Certificates the chains may need besides those the signatures carry: intermediates, and the roots they end at.</summary>
    public IReadOnlyList<X509Certificate2> Certificates { get; init; } = [];

    /// <summary>Revocation lists (RFC 5280), DER. Each is stored for the certificates its issuer signed it for.</summary>
    public IReadOnlyList<byte[]> Crls { get; init; } = [];

    /// <summary>OCSP responses (RFC 6960), DER. Each is stored for the certificate it speaks for.</summary>
    public IReadOnlyList<byte[]> OcspResponses { get; init; } = [];

    /// <summary>
    ///     Where to fetch what a certificate still lacks: its OCSP responder first, then its distribution points. Null fetches
    ///     nothing, and a certificate with no data given is refused.
    /// </summary>
    public IPdfRevocationSource? Source { get; init; }
}
