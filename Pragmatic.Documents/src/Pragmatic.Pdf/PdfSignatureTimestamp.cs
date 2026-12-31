using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>A signature's time-stamp token (PAdES-T), as checked against the signature it should cover.</summary>
public sealed record PdfSignatureTimestamp
{
    /// <summary>The time the authority attests; null when the token cannot be read.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>Whether the token's imprint is the hash of this signature's value; for a document time-stamp, of the bytes its range covers.</summary>
    public bool CoversSignature { get; init; }

    /// <summary>The authority's certificate, as the token carries it, when the token's own signature verifies with it.</summary>
    public X509Certificate2? Authority { get; init; }

    /// <summary>What is wrong with the token; null when it covers the signature and its own signature verifies.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether the token covers the signature and its own signature verifies. Whether the authority is trusted is judged by <see cref="PdfDocument.ReadSignatures(PdfTrustOptions)" />.</summary>
    public bool IsValid => CoversSignature && Problem is null;

    /// <summary>Every certificate the token carries: what the authority's chain may be built from.</summary>
    internal IReadOnlyList<X509Certificate2> Certificates { get; init; } = [];
}
