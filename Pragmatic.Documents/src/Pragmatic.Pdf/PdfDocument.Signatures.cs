using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Signing;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     Signs the document as it stands, its edits included, with the certificate's private key (RSA or ECDSA, SHA-256).
    ///     The signature goes into an incremental update whose byte range covers the whole file but the signature itself, so
    ///     what came before stays as it was and every earlier signature stays valid. The document is then the signed file:
    ///     <see cref="SaveIncremental()" /> returns it, and a later edit or signature is appended after it.
    /// </summary>
    /// <param name="certificate">The signer's certificate, with its private key.</param>
    /// <param name="options">The field, the appearance and the time-stamp; null for an invisible PAdES signature in a new field <c>Signature1</c>.</param>
    /// <returns>
    ///     Nothing; or why it could not be signed (the field is signed already or is not a signature field, the time-stamping
    ///     authority failed); or the part of the file that could not be read. On a failure the document is as it was.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate" /> is null.</exception>
    /// <exception cref="ArgumentException">The certificate has no RSA or ECDSA private key, or the options name no field.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The options name a page the document lacks, or a negative <see cref="PdfSignatureOptions.TimestampRoom" />.</exception>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false: a signature can only be an update of the signed bytes.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> Sign(X509Certificate2 certificate, PdfSignatureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        options ??= new PdfSignatureOptions();
        ArgumentException.ThrowIfNullOrEmpty(options.FieldName, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Chain, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Page, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Page, PageCount, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.TimestampRoom, nameof(options));
        if (!CmsBuilder.CanSign(certificate))
            throw new ArgumentException("The certificate has no RSA or ECDSA private key to sign with.", nameof(certificate));
        if (!CanSaveIncrementally)
        {
            throw new InvalidOperationException(WasRepaired
                ? "The file was repaired: a signature cannot follow its damaged cross-reference data. Save it, open the saved file and sign that."
                : "Pages of another document were inserted, which wrote the document again. Save it, open the saved file and sign that.");
        }

        // Built in full before the document changes, so a failure leaves it as it was.
        var outcome = Guarded(() =>
        {
            var reader = Current();
            var (signed, error) = PdfSigner.Sign(reader, certificate, options);
            if (error is not null)
                return ValueTuple.Create<PdfSignatureError?>(error);
            var adopted = PdfDocumentReader.Open(signed!, Reader.IsEncrypted ? _options.Password : null, Reader.Budget);
            var pages = PdfPageInfoReader.Read(adopted);
            Reader = adopted;
            _openedPages = pages;
            _session = null;
            return ValueTuple.Create<PdfSignatureError?>(null);
        });
        if (outcome.TryGetError(out var read))
            return read;
        return outcome.Value.Item1 is { } refused ? refused : VoidResult<PdfSignatureError, PdfReadError>.Success();
    }

    /// <summary>
    ///     Every signature in the file, each checked against the bytes it covers: the file as opened or last signed, without
    ///     the edits not yet saved.
    /// </summary>
    /// <returns>The signatures, in the order of the field tree, none when the file has none; or the part of the file that could not be read.</returns>
    public Result<IReadOnlyList<PdfSignature>, PdfReadError> ReadSignatures()
        => Guarded<IReadOnlyList<PdfSignature>>(() => SignatureReader.Read(Reader));
}
