using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     A key the process does not hold, that signs a hash when asked and answers at once: an HSM through PKCS#11, a smart
///     card, a key vault. <see cref="PdfDocument.Sign(IPdfSignatureProvider, PdfSignatureOptions?)" /> hands it one SHA-256
///     hash and writes what it returns. For a service that answers later, use
///     <see cref="PdfDocument.PrepareSignature" /> and <see cref="PdfDocument.EmbedSignature" />.
/// </summary>
public interface IPdfSignatureProvider
{
    /// <summary>The signer's certificate, RSA or ECDSA; its private key is not needed.</summary>
    X509Certificate2 Certificate { get; }

    /// <summary>
    ///     Signs a SHA-256 hash with the key of <see cref="Certificate" />: RSA with PKCS#1 v1.5 padding, ECDSA as a DER
    ///     sequence or as IEEE P1363 (r ‖ s). The value is checked with the certificate's public key before it is written.
    /// </summary>
    /// <param name="hash">The 32 bytes to sign.</param>
    /// <returns>The signature value.</returns>
    byte[] SignHash(byte[] hash);
}
