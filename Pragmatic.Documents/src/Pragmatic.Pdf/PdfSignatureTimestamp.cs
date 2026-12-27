using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>A signature's time-stamp token (PAdES-T), as checked against the signature it should cover.</summary>
public sealed record PdfSignatureTimestamp
{
    /// <summary>The time the authority attests; null when the token cannot be read.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>Whether the token's imprint is the hash of this signature's value.</summary>
    public bool CoversSignature { get; init; }

    /// <summary>The authority's certificate, as the token carries it, when the token's own signature verifies with it.</summary>
    public X509Certificate2? Authority { get; init; }

    /// <summary>What is wrong with the token; null when it covers the signature and its own signature verifies.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether the token covers the signature and its own signature verifies. Trust in the authority is the caller's to establish.</summary>
    public bool IsValid => CoversSignature && Problem is null;
}
