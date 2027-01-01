using Pragmatic.Result;

namespace Pragmatic.Pdf;

/// <summary>
///     A form field that could not take what an operation gave it: a name the form lacks, a value the field does not offer, a
///     name already taken. The document is left as it was before the operation.
/// </summary>
public sealed record PdfFieldError : Error
{
    /// <summary>The field's full name, as the operation gave it.</summary>
    public required string Field { get; init; }

    /// <summary>What was wrong.</summary>
    public required PdfFieldFailure Failure { get; init; }

    /// <summary>What was found, for a person.</summary>
    public required string Reason { get; init; }

    /// <inheritdoc />
    public override string Code => Failure switch
    {
        PdfFieldFailure.NotFound => "PDF_FIELD_NOT_FOUND",
        PdfFieldFailure.TakesNoValue => "PDF_FIELD_TAKES_NO_VALUE",
        PdfFieldFailure.ValueNotAllowed => "PDF_FIELD_VALUE_NOT_ALLOWED",
        PdfFieldFailure.MalformedData => "PDF_FIELD_DATA_MALFORMED",
        _ => "PDF_FIELD_EXISTS",
    };

    /// <inheritdoc />
    public override int StatusCode => Failure == PdfFieldFailure.NotFound ? 404 : Failure == PdfFieldFailure.AlreadyExists ? 409 : 422;

    /// <inheritdoc />
    public override string Title => "The form field cannot take this";

    /// <inheritdoc />
    public override string? Description => Reason;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object>? Parameters => new Dictionary<string, object> { ["field"] = Field, ["reason"] = Reason };
}
