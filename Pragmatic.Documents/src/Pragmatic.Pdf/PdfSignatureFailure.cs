namespace Pragmatic.Pdf;

/// <summary>Why a document could not be signed.</summary>
public enum PdfSignatureFailure
{
    /// <summary>The signature field named is already signed: sign another one.</summary>
    AlreadySigned,

    /// <summary>The form has a field by the name given, and it is not a signature field.</summary>
    NotASignatureField,

    /// <summary>The time-stamping authority could not be reached, refused the request, or answered with a token that does not cover the signature.</summary>
    TimestampFailed,

    /// <summary>A signature made outside the process does not verify: a value over another hash or with another key, or a CMS over other bytes.</summary>
    SignatureInvalid,

    /// <summary>A CMS made outside the process is larger than the room the prepared file kept for it.</summary>
    SignatureTooLarge,

    /// <summary>The document cannot be certified: it is certified already, or signed, and a certification must be its first signature.</summary>
    CertificationRefused,

    /// <summary>The document's certification permits no change, another signature included.</summary>
    ChangesNotPermitted,

    /// <summary>
    ///     A certificate of a signature's chain has no revocation data, given or fetched, or its issuer is not among the
    ///     certificates given: long-term validation data would be incomplete.
    /// </summary>
    ValidationDataMissing,
}
