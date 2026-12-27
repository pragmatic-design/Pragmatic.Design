using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     A signature that could not be made: the field is taken, or the time-stamping authority failed. The document is left
///     as it was before the signing.
/// </summary>
public sealed record PdfSignatureError : Error
{
    /// <summary>The signature field the signing was for.</summary>
    public required string Field { get; init; }

    /// <summary>What was wrong.</summary>
    public required PdfSignatureFailure Failure { get; init; }

    /// <summary>What was found, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => Failure switch
    {
        PdfSignatureFailure.AlreadySigned => "PDF_SIGNATURE_FIELD_SIGNED",
        PdfSignatureFailure.NotASignatureField => "PDF_SIGNATURE_NOT_A_SIGNATURE_FIELD",
        _ => "PDF_SIGNATURE_TIMESTAMP_FAILED",
    };

    /// <inheritdoc />
    public override int StatusCode => Failure switch
    {
        PdfSignatureFailure.AlreadySigned => 409,
        PdfSignatureFailure.NotASignatureField => 422,
        _ => 502,
    };

    /// <inheritdoc />
    public override string Title => "The document cannot be signed";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["field"] = Field, ["reason"] = Reason };
}
