using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     The public-key security handler of ISO 32000-1 §7.6.4 (<c>/Adobe.PubSec</c>): the file key is the SHA-1, or for AES-256
///     the SHA-256, of a 20-byte seed followed by every recipient envelope, and four 0xFF bytes when the metadata is not
///     encrypted. Each envelope wraps the seed for one or more certificates. Reads <c>adbe.pkcs7.s3</c>, <c>s4</c> and <c>s5</c>;
///     writes <c>s5</c>, one envelope per recipient so each carries its own permissions. An ISO 32004 MAC is not checked.
/// </summary>
internal static class PublicKeySecurityHandler
{
    private const string DefaultFilter = "DefaultCryptFilter";

    public static PdfCryptor Open(PdfDocumentReader document, PdfDictionary encrypt, X509Certificate2? certificate)
    {
        if (certificate is null)
            throw new PdfReadException(PdfOpenFailure.CertificateRequired, "The file is encrypted for certificates: give a recipient's certificate, with its private key, to open it.");
        var v = document.Get<PdfNumber>(encrypt, "V") is { } vn ? (int)vn.Value : 0;
        var lengthBits = document.Get<PdfNumber>(encrypt, "Length") is { } ln ? (int)ln.Value : 40;
        var filters = CryptFilterSet.Read(document, encrypt, v, lengthBits, CryptMethod.Rc4);

        // With crypt filters the recipients and the metadata flag are in the filter that encrypts; before them, at the top.
        var holder = encrypt;
        if (v >= 4 && document.Get<PdfDictionary>(encrypt, "CF") is { } cf)
        {
            var name = new[] { "StmF", "StrF", "EFF" }.Select(k => document.Get<PdfName>(encrypt, k)?.Value).FirstOrDefault(n => n is not null and not "Identity");
            holder = document.Get<PdfDictionary>(cf, name ?? DefaultFilter) ?? encrypt;
        }

        var recipients = Recipients(document, holder);
        if (recipients.Count == 0)
            throw new PdfReadException(PdfOpenFailure.Damaged, "The file is encrypted for certificates and names no recipient.");
        var encryptMetadata = document.Get<PdfBoolean>(holder, "EncryptMetadata")?.Value ?? document.Get<PdfBoolean>(encrypt, "EncryptMetadata")?.Value ?? true;

        using var key = certificate.GetRSAPrivateKey();
        if (key is null)
            throw new PdfReadException(PdfOpenFailure.NotARecipient, $"The certificate of {certificate.Subject} comes without its RSA private key, which unwraps the file key.");
        (byte[] Seed, int? Permissions)? opened = null;
        foreach (var recipient in recipients)
        {
            opened = RecipientEnvelope.Open(recipient, certificate, key);
            if (opened is not null)
                break;
        }

        var (seed, permissions) = opened ?? throw new PdfReadException(PdfOpenFailure.NotARecipient, $"The certificate of {certificate.Subject} is not one of the file's recipients.");
        var keyLength = v >= 5 ? 32 : Math.Clamp(filters.LengthBits / 8, 5, 16);
        var fileKey = FileKey(v >= 5, seed, recipients, encryptMetadata, keyLength);
        return new PdfCryptor(fileKey, filters.Streams, filters.Strings, filters.Embedded, encryptMetadata, filters.Named) { Permissions = permissions ?? -1 };
    }

    /// <summary>A handler for a new file: a random seed, an envelope per recipient, and the /Encrypt dictionary to write.</summary>
    public static (PdfCryptor Cryptor, PdfDictionary Encrypt) Create(PdfCertificateEncryption encryption)
    {
        var aes256 = encryption.Algorithm == PdfEncryptionAlgorithm.Aes256;
        var seed = RandomNumberGenerator.GetBytes(20);
        // Bit 1 set as Acrobat expects; the reserved bits, and the one that tolerates a missing ISO 32004 MAC, as for /P.
        var recipients = encryption.Recipients
            .Select(r => (ReadOnlyMemory<byte>)RecipientEnvelope.Seal(seed, unchecked((int)0xFFFFF0C1) | (int)(r.Permissions & PdfPermissions.All), r.Certificate))
            .ToList();
        var keyLength = aes256 ? 32 : 16;
        var key = FileKey(aes256, seed, recipients, encryption.EncryptMetadata, keyLength);

        var onlyFiles = encryption.EmbeddedFilesOnly;
        var envelopes = new PdfArray();
        foreach (var recipient in recipients)
            envelopes.Add(new PdfString(recipient.ToArray()));
        var filter = new PdfDictionary()
            .Set("CFM", aes256 ? "AESV3" : "AESV2")
            .Set("AuthEvent", onlyFiles ? "EFOpen" : "DocOpen")
            .Set("Length", keyLength * 8)
            .Set("Recipients", envelopes)
            .Set("EncryptMetadata", PdfBoolean.Of(encryption.EncryptMetadata));
        var encrypt = new PdfDictionary()
            .Set("Filter", "Adobe.PubSec")
            .Set("SubFilter", "adbe.pkcs7.s5")
            .Set("V", aes256 ? 5 : 4)
            .Set("Length", keyLength * 8)
            .Set("EncryptMetadata", PdfBoolean.Of(encryption.EncryptMetadata))
            .Set("CF", new PdfDictionary().Set(DefaultFilter, filter))
            .Set("StmF", onlyFiles ? "Identity" : DefaultFilter)
            .Set("StrF", onlyFiles ? "Identity" : DefaultFilter);
        if (onlyFiles)
            encrypt.Set("EFF", DefaultFilter);
        var method = aes256 ? CryptMethod.AesV3 : CryptMethod.AesV2;
        return (StandardSecurityHandler.Cryptor(key, method, encryption.EncryptMetadata, onlyFiles, -1), encrypt);
    }

    private static List<ReadOnlyMemory<byte>> Recipients(PdfDocumentReader document, PdfDictionary holder)
    {
        var found = new List<ReadOnlyMemory<byte>>();
        switch (document.Resolve(holder["Recipients"]))
        {
            case PdfString single:
                found.Add(single.Bytes);
                break;
            case PdfArray array:
                for (var i = 0; i < array.Count; i++)
                {
                    if (document.Resolve(array[i]) is PdfString recipient)
                        found.Add(recipient.Bytes);
                }

                break;
        }

        return found;
    }

    private static byte[] FileKey(bool sha256, byte[] seed, List<ReadOnlyMemory<byte>> recipients, bool encryptMetadata, int length)
    {
        using var hash = IncrementalHash.CreateHash(sha256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA1);
        hash.AppendData(seed);
        foreach (var recipient in recipients)
            hash.AppendData(recipient.Span);
        if (!encryptMetadata)
            hash.AppendData([0xFF, 0xFF, 0xFF, 0xFF]);
        return hash.GetHashAndReset().AsSpan(0, length).ToArray();
    }
}
