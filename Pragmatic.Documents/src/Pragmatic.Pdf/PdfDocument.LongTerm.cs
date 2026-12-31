using Pragmatic.Pdf.Signing;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Stores long-term validation data (PAdES B-LT) for every signature and document time-stamp in the file: the chain of
    ///     each signer, and of the authority of each time-stamp, with revocation data from each certificate's issuer, in the
    ///     catalog's DSS, with a VRI entry for each signature. It goes into an incremental update, so every signature stays valid,
    ///     and it is permitted whatever the document's certification. What the DSS holds already is kept. The document is then the
    ///     updated file, which <see cref="SaveIncremental()" /> returns.
    /// </summary>
    /// <param name="options">The certificates and revocation data to store, and where to fetch what is missing; null for none, and nothing fetched.</param>
    /// <returns>
    ///     Nothing; or <see cref="PdfSignatureFailure.ValidationDataMissing" /> for the first signature whose chain lacks a
    ///     certificate or revocation data, with why; or the part of the file that could not be read. On a failure the document
    ///     is as it was.
    /// </returns>
    /// <exception cref="ArgumentNullException">One of the options' lists is null.</exception>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> AddValidationData(PdfValidationDataOptions? options = null)
    {
        options ??= new PdfValidationDataOptions();
        ArgumentNullException.ThrowIfNull(options.Certificates, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Crls, nameof(options));
        ArgumentNullException.ThrowIfNull(options.OcspResponses, nameof(options));
        RequireIncremental();
        return Outcome(Guarded(() => ValueTuple.Create(AdoptOrRefuse(ValidationDataWriter.Write(Current(), options)))));
    }

    /// <summary>
    ///     Time-stamps the document as it stands (PAdES B-LTA): a new, invisible field whose value is the authority's RFC 3161
    ///     token over the whole file, validation data included. Repeated after <see cref="AddValidationData" /> for the last
    ///     time-stamp's authority, it extends the proof beyond that authority's life. It is permitted whatever the document's
    ///     certification. The document is then the time-stamped file, which <see cref="SaveIncremental()" /> returns.
    /// </summary>
    /// <param name="authority">The time-stamping authority.</param>
    /// <param name="options">The field and the room for the token; null for the defaults.</param>
    /// <returns>
    ///     Nothing; or <see cref="PdfSignatureFailure.TimestampFailed" /> when the authority fails, refuses, or answers with a
    ///     token that does not fit; <see cref="PdfSignatureFailure.AlreadySigned" /> when a field of that name exists; or the
    ///     part of the file that could not be read. On a failure the document is as it was.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="authority" /> is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options' <see cref="PdfDocumentTimestampOptions.TimestampRoom" /> is not positive.</exception>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false, or the document has no page for the field's widget.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> AddDocumentTimestamp(IPdfTimestampAuthority authority, PdfDocumentTimestampOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(authority);
        options ??= new PdfDocumentTimestampOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.TimestampRoom, nameof(options));
        if (options.FieldName is not null)
            ArgumentException.ThrowIfNullOrEmpty(options.FieldName, nameof(options));
        RequireIncremental();
        if (PageCount == 0)
            throw new InvalidOperationException("The document has no page to hold the time-stamp's field.");
        return Outcome(Guarded(() => ValueTuple.Create(AdoptOrRefuse(DocumentTimestamper.Stamp(Current(), authority, options)))));
    }

    private PdfSignatureError? AdoptOrRefuse((byte[]? File, PdfSignatureError? Error) outcome)
    {
        if (outcome.Error is not null)
            return outcome.Error;
        Adopt(outcome.File!);
        return null;
    }

    private void RequireIncremental()
    {
        if (!CanSaveIncrementally)
        {
            throw new InvalidOperationException(WasRepaired
                ? "The file was repaired: an update cannot follow its damaged cross-reference data. Save it, open the saved file and update that."
                : "Pages of another document were inserted, which wrote the document again. Save it, open the saved file and update that.");
        }
    }
}
