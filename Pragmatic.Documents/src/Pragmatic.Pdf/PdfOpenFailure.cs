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

    /// <summary>The file is encrypted by a security handler other than the standard one (a certificate, a plug-in).</summary>
    UnsupportedSecurity,

    /// <summary>The file went past one of the <see cref="PdfReadLimits" />, named by <see cref="PdfOpenError.Limit" />.</summary>
    LimitExceeded,
}
