namespace Pragmatic.Pdf.Signing;

/// <summary>
///     What one OCSP single response says about a certificate (RFC 6960 §4.2.1): good, or revoked at a time, for the period
///     from <paramref name="ThisUpdate" /> to <paramref name="NextUpdate" />.
/// </summary>
internal sealed record OcspAnswer(DateTimeOffset ThisUpdate, DateTimeOffset? NextUpdate, DateTimeOffset? RevokedAt);
