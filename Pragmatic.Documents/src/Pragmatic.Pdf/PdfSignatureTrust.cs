using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     Whether a signer is one to trust: its certificate chained to a trusted root, and checked against revocation data, at the
///     time the signature is judged at. That time is the one a time-stamp attests, when the signature carries a valid token
///     from a trusted authority, since that proves the signature existed then; otherwise it is now.
/// </summary>
public sealed record PdfSignatureTrust
{
    /// <summary>The time the chain and the revocation data were judged at.</summary>
    public required DateTimeOffset ValidationTime { get; init; }

    /// <summary>Whether <see cref="ValidationTime" /> is the time-stamp's: the token is valid and its authority chains to a trusted root.</summary>
    public bool TimeFromTimestamp { get; init; }

    /// <summary>Whether the signer's certificate chains to a trusted root, every certificate in the chain valid at <see cref="ValidationTime" />.</summary>
    public bool ChainTrusted { get; init; }

    /// <summary>The chain, from the signer's certificate to the root; as far as it could be built when it is not trusted.</summary>
    public IReadOnlyList<X509Certificate2> Chain { get; init; } = [];

    /// <summary>What the revocation data says about the chain; <see cref="PdfRevocationStatus.Unknown" /> when the chain is not trusted.</summary>
    public PdfRevocationStatus Revocation { get; init; }

    /// <summary>
    ///     When the revoked certificate of the chain was revoked: at or before <see cref="ValidationTime" /> when
    ///     <see cref="Revocation" /> is <see cref="PdfRevocationStatus.Revoked" />, after it when a certificate was revoked once
    ///     the signature existed, which leaves the signature good. Null when no certificate is listed as revoked.
    /// </summary>
    public DateTimeOffset? RevokedAt { get; init; }

    /// <summary>The certificate listed as revoked; null when none is.</summary>
    public X509Certificate2? RevokedCertificate { get; init; }

    /// <summary>Why the signer is not trusted, or its revocation not known; null when it is trusted and not revoked.</summary>
    public string? Problem { get; init; }

    /// <summary>Whether the chain is trusted and the revocation data says no certificate of it was revoked.</summary>
    public bool IsTrusted => ChainTrusted && Revocation == PdfRevocationStatus.Good;
}
