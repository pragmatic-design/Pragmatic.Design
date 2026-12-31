using System.Security.Cryptography;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Security;

namespace Pragmatic.Pdf.Writing;

internal sealed partial class PdfFileWriter
{
    /// <summary>
    ///     Encrypts everything written from here on with passwords: strings and streams under a new file key, the /Encrypt
    ///     dictionary itself written plain and named in the trailer. AES-128 and RC4 mix the file's first identifier into the
    ///     key, so the identifier is chosen now, at random, and the trailer carries it. Call before the first object.
    /// </summary>
    public void UseStandardEncryption(PdfEncryption encryption)
    {
        CheckNothingWritten();
        var firstId = encryption.Algorithm == PdfEncryptionAlgorithm.Aes256 ? null : RandomNumberGenerator.GetBytes(16);
        var (cryptor, dictionary) = StandardSecurityHandler.Create(encryption, firstId ?? []);
        UseEncryption(cryptor, dictionary);
        _firstId = firstId;
    }

    /// <summary>Encrypts everything written from here on for certificates, as <see cref="UseStandardEncryption" /> does for passwords.</summary>
    public void UseCertificateEncryption(PdfCertificateEncryption encryption)
    {
        CheckNothingWritten();
        var (cryptor, dictionary) = PublicKeySecurityHandler.Create(encryption);
        UseEncryption(cryptor, dictionary);
    }

    public bool IsEncrypted => _security is not null;

    private void CheckNothingWritten()
    {
        if (_security is not null)
            throw new InvalidOperationException("Encryption is already set up.");
        for (var i = 1; i < _offsets.Count; i++)
        {
            if (_offsets[i] != Unwritten)
                throw new InvalidOperationException("Encryption must be set up before any object is written.");
        }
    }

    private void UseEncryption(PdfCryptor cryptor, PdfDictionary dictionary)
    {
        _encryptDictionary = Allocate();
        BeginObject(_encryptDictionary.Value);
        dictionary.WriteTo(_buffer); // its strings are the keys to the rest: never encrypted
        EndObject();
        _security = cryptor;
    }

    // The closure is made only when the file is encrypted: one capturing the parameter here would be allocated on
    // every call, encrypted or not, since the compiler builds it at the method's entry.
    private Func<byte[], byte[]>? StringEncryptor(PdfReference reference)
        => _security is { } security ? Encryptor(security, reference) : null;

    private static Func<byte[], byte[]> Encryptor(PdfCryptor security, PdfReference reference)
        => bytes => security.EncryptString(bytes, reference);
}
