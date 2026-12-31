using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Signing;
using Pragmatic.Result;

namespace Pragmatic.Pdf;

public sealed partial class PdfDocument
{
    /// <summary>
    ///     The first of two steps for a key that answers later, such as a cloud signing service: writes the signature's field
    ///     and room, and hands out the hash to sign and the document's digest. The document does not change until
    ///     <see cref="EmbedSignature" /> or <see cref="EmbedCms" /> takes the answer; the edits made before this call are part of
    ///     what is signed, and an edit made after it makes the prepared signature unusable.
    /// </summary>
    /// <param name="certificate">The signer's certificate, RSA or ECDSA; its private key is not needed.</param>
    /// <param name="options">As for <see cref="Sign(X509Certificate2, PdfSignatureOptions?)" />; the time-stamp is asked for when the value comes back.</param>
    /// <returns>
    ///     The prepared signature; or why it cannot be (the field is signed already or is not a signature field, the
    ///     time-stamping authority failed the measuring request); or the part of the file that could not be read.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="certificate" /> is null.</exception>
    /// <exception cref="ArgumentException">The certificate has neither an RSA nor an ECDSA key, or the options are wrong as for <see cref="Sign(X509Certificate2, PdfSignatureOptions?)" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As for <see cref="Sign(X509Certificate2, PdfSignatureOptions?)" />.</exception>
    /// <exception cref="InvalidOperationException"><see cref="CanSaveIncrementally" /> is false.</exception>
    public Result<PdfPreparedSignature, PdfSignatureError, PdfReadError> PrepareSignature(X509Certificate2 certificate, PdfSignatureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!CmsBuilder.CanVerify(certificate))
            throw new ArgumentException("The certificate has neither an RSA nor an ECDSA key.", nameof(certificate));
        var checkedOptions = CheckSigning(options);
        var outcome = Guarded(() =>
        {
            // The edits so far become the file the signature covers, so a later edit is seen as one.
            if (_session is { HasChanges: true })
                Adopt(Current().Data.ToArray());
            var (file, refused) = PdfSigner.Prepare(Reader, certificate, checkedOptions);
            return (Prepared: file is null ? null : new PdfPreparedSignature(file, Reader), Refused: refused);
        });
        if (outcome.TryGetError(out var read))
            return read;
        return outcome.Value.Refused is { } error ? error : outcome.Value.Prepared!;
    }

    /// <summary>
    ///     The second step: signs the document with the value a key returned for <see cref="PdfPreparedSignature.HashToSign" />,
    ///     checked with the certificate's public key, and time-stamped when the options asked. The document is then the signed
    ///     file, as after <see cref="Sign(X509Certificate2, PdfSignatureOptions?)" />.
    /// </summary>
    /// <param name="prepared">What <see cref="PrepareSignature" /> returned for this document.</param>
    /// <param name="signature">RSA PKCS#1 v1.5, or ECDSA as a DER sequence or as IEEE P1363 (r ‖ s).</param>
    /// <returns>
    ///     Nothing; or <see cref="PdfSignatureFailure.SignatureInvalid" /> when the value does not verify, or the time-stamping
    ///     authority failed; or the part of the file that could not be read. On a failure the document is as it was, and the
    ///     prepared signature can take another value.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The document changed since the signature was prepared, or it was prepared for another document.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> EmbedSignature(PdfPreparedSignature prepared, byte[] signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        CheckPrepared(prepared);
        return Finish(() => PdfSigner.Complete(prepared.File, signature));
    }

    /// <summary>
    ///     The second step for a service that builds the CMS itself over <see cref="PdfPreparedSignature.DocumentDigest" />:
    ///     the CMS is checked over the bytes the signature covers and written as it came, unsigned attributes such as a
    ///     time-stamp included. The options' time-stamping authority is not asked.
    /// </summary>
    /// <param name="prepared">What <see cref="PrepareSignature" /> returned for this document.</param>
    /// <param name="cms">The DER of a detached CMS SignedData.</param>
    /// <returns>
    ///     Nothing; or <see cref="PdfSignatureFailure.SignatureInvalid" /> when it does not verify over the covered bytes,
    ///     <see cref="PdfSignatureFailure.SignatureTooLarge" /> when it is larger than <see cref="PdfPreparedSignature.Room" />;
    ///     or the part of the file that could not be read. On a failure the document is as it was.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidOperationException">The document changed since the signature was prepared, or it was prepared for another document.</exception>
    public VoidResult<PdfSignatureError, PdfReadError> EmbedCms(PdfPreparedSignature prepared, byte[] cms)
    {
        ArgumentNullException.ThrowIfNull(cms);
        CheckPrepared(prepared);
        return Finish(() =>
        {
            var file = prepared.File;
            if (cms.Length <= file.Room)
            {
                var check = PdfSigner.Check(file, cms);
                if (!check.DigestMatches || !check.SignatureValid)
                {
                    return (null, new PdfSignatureError
                    {
                        Field = file.Options.FieldName, Failure = PdfSignatureFailure.SignatureInvalid,
                        Reason = "The CMS does not verify over the bytes the signature covers: " + check.Problem,
                    });
                }
            }

            return PdfSigner.Embed(file, cms);
        });
    }

    private void CheckPrepared(PdfPreparedSignature prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (!ReferenceEquals(prepared.Source, Reader) || _session is { HasChanges: true })
            throw new InvalidOperationException("The document changed since the signature was prepared, or the signature was prepared for another document: prepare it again.");
    }

    private VoidResult<PdfSignatureError, PdfReadError> Finish(Func<(byte[]? Signed, PdfSignatureError? Error)> complete)
    {
        var outcome = Guarded(() =>
        {
            var (signed, error) = complete();
            if (error is not null)
                return ValueTuple.Create<PdfSignatureError?>(error);
            Adopt(signed!);
            return ValueTuple.Create<PdfSignatureError?>(null);
        });
        return Outcome(outcome);
    }
}
