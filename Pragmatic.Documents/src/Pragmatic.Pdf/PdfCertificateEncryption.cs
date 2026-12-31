using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf;

/// <summary>
///     How a file is encrypted for certificates when it is written: the public-key security handler (<c>Adobe.PubSec</c>,
///     <c>adbe.pkcs7.s5</c>, ISO 32000-1 §7.6.4). The file key is wrapped once for each recipient, by RSA key transport in a CMS
///     envelope, so each opens the file with their own private key and their own permissions; no password is involved.
/// </summary>
public sealed record PdfCertificateEncryption
{
    /// <summary>The people the file is encrypted for; at least one.</summary>
    public required IReadOnlyList<PdfEncryptionRecipient> Recipients { get; init; }

    /// <summary>The cipher: <see cref="PdfEncryptionAlgorithm.Aes256" />, the default, or <see cref="PdfEncryptionAlgorithm.Aes128" />.</summary>
    public PdfEncryptionAlgorithm Algorithm { get; init; } = PdfEncryptionAlgorithm.Aes256;

    /// <summary>Whether the XMP metadata stream is encrypted with the rest, as <see cref="PdfEncryption.EncryptMetadata" />.</summary>
    public bool EncryptMetadata { get; init; } = true;

    /// <summary>Encrypt only the embedded files, as <see cref="PdfEncryption.EmbeddedFilesOnly" />.</summary>
    public bool EmbeddedFilesOnly { get; init; }

    /// <summary>Refuses an encryption a caller got wrong.</summary>
    internal void Check()
    {
        ArgumentNullException.ThrowIfNull(Recipients);
        if (Recipients.Count == 0)
            throw new ArgumentException("A file encrypted for certificates needs at least one recipient, or nobody could open it.", nameof(Recipients));
        if (Algorithm == PdfEncryptionAlgorithm.Rc4)
            throw new ArgumentException("Certificate encryption is written with AES-256 or AES-128; RC4 is not offered for it.", nameof(Algorithm));
        foreach (var recipient in Recipients)
        {
            ArgumentNullException.ThrowIfNull(recipient);
            ArgumentNullException.ThrowIfNull(recipient.Certificate);
            using var key = recipient.Certificate.GetRSAPublicKey();
            if (key is null)
                throw new ArgumentException($"The certificate of {recipient.Certificate.Subject} has no RSA public key: only RSA key transport is written.", nameof(Recipients));
        }
    }
}
