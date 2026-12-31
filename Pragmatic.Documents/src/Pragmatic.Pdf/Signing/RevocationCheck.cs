using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>What the revocation data says about a chain: its status, the certificate listed as revoked and when, and what is missing.</summary>
internal sealed record RevocationCheck(PdfRevocationStatus Status, X509Certificate2? RevokedCertificate, DateTimeOffset? RevokedAt, string? Problem);
