using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     A signature found in a document, and what checking it against the bytes it covers gave. The check is cryptographic:
///     the bytes are the ones signed, and the signature verifies with the certificate it carries. Whether that certificate is
///     one to trust, and was valid when it signed, is in <see cref="Trust" /> when the signatures are read with
///     <see cref="PdfDocument.ReadSignatures(PdfTrustOptions)" />.
/// </summary>
public sealed record PdfSignature
{
    /// <summary>The signature field's full name.</summary>
    public required string FieldName { get; init; }

    /// <summary>The signature's kind as the file names it: <c>ETSI.CAdES.detached</c>, <c>adbe.pkcs7.detached</c>, <c>ETSI.RFC3161</c>, or another.</summary>
    public required string SubFilter { get; init; }

    /// <summary>
    ///     Whether this is a document time-stamp (<c>ETSI.RFC3161</c>): a token over the file up to it, whose authority is
    ///     <see cref="Signer" /> and whose time is <see cref="Timestamp" />'s. Nobody signs it.
    /// </summary>
    public bool IsDocumentTimestamp { get; init; }

    /// <summary>The signer's name, as the signature dictionary gives it.</summary>
    public string? SignerName { get; init; }

    /// <summary>Why the document was signed.</summary>
    public string? Reason { get; init; }

    /// <summary>Where it was signed.</summary>
    public string? Location { get; init; }

    /// <summary>The signing time the signature dictionary states. The signer's own claim: a time-stamp is what attests it.</summary>
    public DateTimeOffset? Time { get; init; }

    /// <summary>
    ///     Whether the signature covers the file to its end. Only the last signature does when another was added after it, and
    ///     that is how it should be: what came after is an update the earlier signer did not sign.
    /// </summary>
    public bool CoversWholeDocument { get; init; }

    /// <summary>Whether the digest of the bytes the signature covers is the one it signed: false when a covered byte changed.</summary>
    public bool DigestMatches { get; init; }

    /// <summary>Whether the signature verifies with the public key of the certificate it carries.</summary>
    public bool SignatureValid { get; init; }

    /// <summary>The signer's certificate, as the signature carries it.</summary>
    public X509Certificate2? Signer { get; init; }

    /// <summary>The signing time among the signed attributes, which a <c>adbe.pkcs7.detached</c> signature carries.</summary>
    public DateTimeOffset? SigningTime { get; init; }

    /// <summary>The time-stamp token the signature carries; null when it has none.</summary>
    public PdfSignatureTimestamp? Timestamp { get; init; }

    /// <summary>What is wrong with the signature; null when it is valid.</summary>
    public string? Problem { get; init; }

    /// <summary>The level the signature certifies the document at; null for an approval signature.</summary>
    public PdfCertification? Certification { get; init; }

    /// <summary>The fields the signature locks; null when it locks none.</summary>
    public PdfFieldLock? FieldLock { get; init; }

    /// <summary>
    ///     The changes made after the signature, each judged against the document's certification and this signature's field
    ///     lock; empty when the signature covers the whole document. Without either, every change is permitted, and listed.
    /// </summary>
    public IReadOnlyList<PdfDocumentChange> Changes { get; init; } = [];

    /// <summary>Whether the signer is trusted and not revoked; null when the signatures were read without trust options, or the signature carries no certificate.</summary>
    public PdfSignatureTrust? Trust { get; init; }

    /// <summary>Whether the covered bytes are the ones signed and the signature verifies.</summary>
    public bool IsValid => DigestMatches && SignatureValid;

    /// <summary>Whether every change made after the signature is one its permissions allow.</summary>
    public bool ChangesPermitted => Changes.All(static c => c.Permitted);
}
