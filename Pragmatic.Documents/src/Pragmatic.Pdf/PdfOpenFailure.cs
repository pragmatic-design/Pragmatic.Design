namespace Pragmatic.Pdf;

/// <summary>Why a file did not open, in a <see cref="PdfOpenError" />.</summary>
public enum PdfOpenFailure
{
    /// <summary>The data is not a PDF: no <c>%PDF</c> header in its first kilobyte.</summary>
    NotAPdf,

    /// <summary>The file is a PDF too damaged to read, even after repair: no catalog, no page tree, a stream that never ends.</summary>
    Damaged,

    /// <summary>The file is encrypted, and opening it needs a password that was not given.</summary>
    PasswordRequired,

    /// <summary>The file is encrypted, and the password given is neither its user nor its owner password.</summary>
    WrongPassword,

    /// <summary>
    ///     The file is encrypted by a security handler this library does not implement (a plug-in), or by a form of one it does
    ///     not read: an elliptic-curve recipient, a cipher it does not know.
    /// </summary>
    UnsupportedSecurity,

    /// <summary>The file is encrypted for certificates, and opening it needs a recipient's certificate that was not given.</summary>
    CertificateRequired,

    /// <summary>
    ///     The file is encrypted for certificates, and the certificate given is not one of its recipients, or comes without the
    ///     private key that unwraps the file key.
    /// </summary>
    NotARecipient,

    /// <summary>The file went past one of the <see cref="PdfReadLimits" />, named by <see cref="PdfOpenError.Limit" />.</summary>
    LimitExceeded,
}
