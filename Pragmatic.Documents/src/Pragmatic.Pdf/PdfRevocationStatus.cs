namespace Pragmatic.Pdf;

/// <summary>What the revocation data says about the certificates of a signer's chain at the time the signature is judged at.</summary>
public enum PdfRevocationStatus
{
    /// <summary>
    ///     At least one certificate has no revocation data that speaks for that time: none was given, or what was given is stale,
    ///     does not name it, or is not signed by its issuer.
    /// </summary>
    Unknown,

    /// <summary>Every certificate but the trust anchor has revocation data, signed by its issuer, that says it was not revoked then.</summary>
    Good,

    /// <summary>A certificate of the chain was revoked at or before that time.</summary>
    Revoked,
}
