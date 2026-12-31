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
    /// <exception cref="ArgumentException">
    ///     The certificate has no RSA or ECDSA private key, the options name no field, or their appearance image is neither a
    ///     PNG nor a JPEG.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">The options name a page the document lacks, or a negative <see cref="PdfSignatureOptions.TimestampRoom" />.</exception>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false: a signature can only be an update of the signed bytes.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> Sign(X509Certificate2 certificate, PdfSignatureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!CmsBuilder.CanSign(certificate))
            throw new ArgumentException("The certificate has no RSA or ECDSA private key to sign with.", nameof(certificate));
        return SignWith(certificate, CheckSigning(options), hash => CmsBuilder.SignWithPrivateKey(certificate, hash));
    }

    /// <summary>
    ///     Signs the document as <see cref="Sign(X509Certificate2, PdfSignatureOptions?)" /> does, with a key the process does
    ///     not hold: the provider is asked once, for the signature of a SHA-256 hash, and its answer is checked with the
    ///     certificate's public key before it is written.
    /// </summary>
    /// <param name="provider">The key: an HSM, a smart card, a key vault.</param>
    /// <param name="options">As for the certificate's own key.</param>
    /// <returns>
    ///     As for the certificate's own key; and <see cref="PdfSignatureFailure.SignatureInvalid" /> when the provider's value
    ///     does not verify.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="provider" /> or its certificate is null.</exception>
    /// <exception cref="ArgumentException">The provider's certificate has neither an RSA nor an ECDSA key, or the options are wrong as for the other overload.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As for the certificate's own key.</exception>
    /// <exception cref="InvalidOperationException">As for the certificate's own key.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> Sign(IPdfSignatureProvider provider, PdfSignatureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        var certificate = provider.Certificate;
        ArgumentNullException.ThrowIfNull(certificate, nameof(provider));
        if (!CmsBuilder.CanVerify(certificate))
            throw new ArgumentException("The provider's certificate has neither an RSA nor an ECDSA key.", nameof(provider));
        return SignWith(certificate, CheckSigning(options), provider.SignHash);
    }

    /// <summary>
    ///     Every signature in the file, each checked against the bytes it covers: the file as opened or last signed, without
    ///     the edits not yet saved.
    /// </summary>
    /// <returns>The signatures, in the order of the field tree, none when the file has none; or the part of the file that could not be read.</returns>
    public Result<IReadOnlyList<PdfSignature>, PdfReadError> ReadSignatures()
        => Guarded<IReadOnlyList<PdfSignature>>(() => SignatureReader.Read(Reader, trust: null));

    /// <summary>
    ///     Every signature in the file, checked as <see cref="ReadSignatures()" /> checks it, and its signer judged: the chain to
    ///     the trusted roots and the revocation data the options give, at the time a trusted time-stamp attests or now
    ///     (<see cref="PdfSignature.Trust" />). The file's DSS is read as part of the options; the network is reached only through
    ///     the options' <see cref="PdfTrustOptions.RevocationSource" />, for revocation data nothing given holds.
    /// </summary>
    /// <param name="trust">The roots, the intermediates and the revocation data.</param>
    /// <returns>The signatures, each with its trust; or the part of the file that could not be read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="trust" /> or one of its lists is null.</exception>
    public Result<IReadOnlyList<PdfSignature>, PdfReadError> ReadSignatures(PdfTrustOptions trust)
    {
        ArgumentNullException.ThrowIfNull(trust);
        ArgumentNullException.ThrowIfNull(trust.TrustedRoots, nameof(trust));
        ArgumentNullException.ThrowIfNull(trust.Intermediates, nameof(trust));
        ArgumentNullException.ThrowIfNull(trust.Crls, nameof(trust));
        ArgumentNullException.ThrowIfNull(trust.OcspResponses, nameof(trust));
        return Guarded<IReadOnlyList<PdfSignature>>(() => SignatureReader.Read(Reader, trust));
    }

    private VoidResult<PdfSignatureError, PdfReadError> SignWith(X509Certificate2 certificate, PdfSignatureOptions options, Func<byte[], byte[]> signHash)
    {
        // Built in full before the document changes, so a failure leaves it as it was.
        var outcome = Guarded(() =>
        {
            var (file, refused) = PdfSigner.Prepare(Current(), certificate, options);
            if (refused is not null)
                return ValueTuple.Create<PdfSignatureError?>(refused);
            var (signed, error) = PdfSigner.Complete(file!, signHash(file!.HashToSign));
            if (error is not null)
                return ValueTuple.Create<PdfSignatureError?>(error);
            Adopt(signed!);
            return ValueTuple.Create<PdfSignatureError?>(null);
        });
        return Outcome(outcome);
    }

    /// <summary>The options checked as every signing checks them; the defaults when null.</summary>
    private PdfSignatureOptions CheckSigning(PdfSignatureOptions? options)
    {
        options ??= new PdfSignatureOptions();
        ArgumentException.ThrowIfNullOrEmpty(options.FieldName, nameof(options));
        ArgumentNullException.ThrowIfNull(options.Chain, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Page, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Page, PageCount, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.TimestampRoom, nameof(options));
        if (!CanSaveIncrementally)
        {
            throw new InvalidOperationException(WasRepaired
                ? "The file was repaired: a signature cannot follow its damaged cross-reference data. Save it, open the saved file and sign that."
                : "Pages of another document were inserted, which wrote the document again. Save it, open the saved file and sign that.");
        }

        return options;
    }

    /// <summary>Makes the signed file the document: what is saved, and what a later edit or signature follows.</summary>
    private void Adopt(byte[] signed)
    {
        var adopted = PdfDocumentReader.Open(signed, Reader.IsEncrypted ? _options.Password : null, Reader.Budget);
        var pages = PdfPageInfoReader.Read(adopted);
        Reader = adopted;
        _openedPages = pages;
        _session = null;
    }

    private static VoidResult<PdfSignatureError, PdfReadError> Outcome(Result<ValueTuple<PdfSignatureError?>, PdfReadError> outcome)
    {
        if (outcome.TryGetError(out var read))
            return read;
        return outcome.Value.Item1 is { } refused ? refused : VoidResult<PdfSignatureError, PdfReadError>.Success();
    }
}
