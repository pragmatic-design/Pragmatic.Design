using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     A file that did not open, for a reason its caller can act on: ask for a password, raise a limit, tell the person who
///     sent it. <see cref="Failure" /> says which; <see cref="Reason" /> says what was found, for a person.
/// </summary>
/// <example>
///     <code>
/// var opened = PdfDocument.Open(bytes);
/// if (opened.TryGetError(out var error) &amp;&amp; error.Failure == PdfOpenFailure.PasswordRequired)
///     opened = PdfDocument.Open(bytes, new PdfOpenOptions { Password = AskForPassword() });
///     </code>
/// </example>
public sealed record PdfOpenError : Error
{
    /// <summary>Why the file did not open.</summary>
    public required PdfOpenFailure Failure { get; init; }

    /// <summary>The limit the file went past, when <see cref="Failure" /> is <see cref="PdfOpenFailure.LimitExceeded" />; null otherwise.</summary>
    public PdfReadLimit? Limit { get; init; }

    /// <summary>What was found, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => Failure switch
    {
        PdfOpenFailure.NotAPdf => "PDF_NOT_A_PDF",
        PdfOpenFailure.Damaged => "PDF_DAMAGED",
        PdfOpenFailure.PasswordRequired => "PDF_PASSWORD_REQUIRED",
        PdfOpenFailure.WrongPassword => "PDF_WRONG_PASSWORD",
        PdfOpenFailure.UnsupportedSecurity => "PDF_UNSUPPORTED_SECURITY",
        PdfOpenFailure.CertificateRequired => "PDF_CERTIFICATE_REQUIRED",
        PdfOpenFailure.NotARecipient => "PDF_NOT_A_RECIPIENT",
        _ => "PDF_LIMIT_EXCEEDED",
    };

    /// <inheritdoc />
    public override int StatusCode => 422;

    /// <inheritdoc />
    public override string Title => "The PDF cannot be opened";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["reason"] = Reason };

    /// <inheritdoc />
    public override void WriteExtensions(IDictionary<string, object?> extensions)
    {
        extensions["failure"] = Failure.ToString();
        if (Limit is { } limit)
            extensions["limit"] = limit.ToString();
    }
}
