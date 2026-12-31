using System.Security.Cryptography;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Security;

internal static partial class StandardSecurityHandler
{
    // Writing: a new handler from passwords, and the /Encrypt dictionary that goes into the file, unencrypted.

    /// <summary>
    ///     A handler for a new file, with a random file key: AES-256 revision 6 (ISO 32000-2 algorithms 8 to 10), AES-128
    ///     revision 4 or RC4-128 revision 3 (ISO 32000-1 algorithms 2, 3 and 5). The older revisions mix the file's first
    ///     identifier into the key, so it is given here and the writer puts it in the trailer.
    /// </summary>
    public static (PdfCryptor Cryptor, PdfDictionary Encrypt) Create(PdfEncryption encryption, byte[] firstId)
        => encryption.Algorithm == PdfEncryptionAlgorithm.Aes256 ? CreateAes256(encryption) : CreateLegacy(encryption, firstId);

    private static (PdfCryptor, PdfDictionary) CreateAes256(PdfEncryption encryption)
    {
        var permissions = encryption.PValue;
        var key = RandomNumberGenerator.GetBytes(32);
        var user = R6PasswordBytes(SaslPrep.TryPrepare(encryption.UserPassword) ?? encryption.UserPassword);
        var owner = R6PasswordBytes(SaslPrep.TryPrepare(encryption.OwnerPassword) ?? encryption.OwnerPassword);

        // U: hash(password + validation salt) + validation salt + key salt; UE: the file key under hash(password + key salt).
        var userValidation = RandomNumberGenerator.GetBytes(8);
        var userKeySalt = RandomNumberGenerator.GetBytes(8);
        var u = new byte[48];
        HashR6(6, user, userValidation, []).CopyTo(u, 0);
        userValidation.CopyTo(u, 32);
        userKeySalt.CopyTo(u, 40);
        var ue = AesNoPaddingEncrypt(HashR6(6, user, userKeySalt, []), key);

        var ownerValidation = RandomNumberGenerator.GetBytes(8);
        var ownerKeySalt = RandomNumberGenerator.GetBytes(8);
        var o = new byte[48];
        HashR6(6, owner, ownerValidation, u).CopyTo(o, 0);
        ownerValidation.CopyTo(o, 32);
        ownerKeySalt.CopyTo(o, 40);
        var oe = AesNoPaddingEncrypt(HashR6(6, owner, ownerKeySalt, u), key);

        // Perms: the permissions, the metadata flag and "adb", AES-256 ECB under the file key.
        var perms = new byte[16];
        perms[0] = (byte)permissions;
        perms[1] = (byte)(permissions >> 8);
        perms[2] = (byte)(permissions >> 16);
        perms[3] = (byte)(permissions >> 24);
        perms[4] = perms[5] = perms[6] = perms[7] = 0xFF;
        perms[8] = encryption.EncryptMetadata ? (byte)'T' : (byte)'F';
        perms[9] = (byte)'a';
        perms[10] = (byte)'d';
        perms[11] = (byte)'b';
        RandomNumberGenerator.Fill(perms.AsSpan(12, 4));
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            perms = aes.EncryptEcb(perms, PaddingMode.None);
        }

        var encrypt = Filtered(encryption, version: 5, revision: 6, lengthBits: 256, "AESV3", filterLength: 32)
            .Set("O", new PdfString(o))
            .Set("U", new PdfString(u))
            .Set("OE", new PdfString(oe))
            .Set("UE", new PdfString(ue))
            .Set("P", permissions)
            .Set("Perms", new PdfString(perms));
        return (Cryptor(key, CryptMethod.AesV3, encryption.EncryptMetadata, encryption.EmbeddedFilesOnly, permissions), encrypt);
    }

    private static (PdfCryptor, PdfDictionary) CreateLegacy(PdfEncryption encryption, byte[] firstId)
    {
        const int length = 16;
        var permissions = encryption.PValue;
        var aes = encryption.Algorithm == PdfEncryptionAlgorithm.Aes128;
        var revision = aes ? 4 : 3;
        var user = PasswordBytes(encryption.UserPassword);

        // Algorithm 3: the user password padded, RC4 under the owner key and nineteen variations of it.
        var ownerKey = OwnerKey(revision, length, PasswordBytes(encryption.OwnerPassword));
        var o = PdfCryptor.Rc4(ownerKey, user);
        for (var i = 1; i <= 19; i++)
            o = PdfCryptor.Rc4(XorKey(ownerKey, i), o);

        // Algorithm 2 for the key, algorithm 5 for /U: its 16 bytes, then 16 arbitrary ones.
        var key = ComputeKeyAlgorithm2(revision, length, user, o, permissions, firstId, encryption.EncryptMetadata);
        var u = new byte[32];
        UserCheckValue(key, firstId).AsSpan(0, 16).CopyTo(u);
        RandomNumberGenerator.Fill(u.AsSpan(16));

        var encrypt = aes
            ? Filtered(encryption, version: 4, revision: 4, lengthBits: 128, "AESV2", filterLength: 16)
            : new PdfDictionary().Set("Filter", "Standard").Set("V", 2).Set("R", 3).Set("Length", 128);
        encrypt.Set("O", new PdfString(o)).Set("U", new PdfString(u)).Set("P", permissions);
        return (Cryptor(key, aes ? CryptMethod.AesV2 : CryptMethod.Rc4, encryption.EncryptMetadata, encryption.EmbeddedFilesOnly, permissions), encrypt);
    }

    /// <summary>The dictionary of a handler with crypt filters: one filter, StdCF, for everything, or for the embedded files only.</summary>
    private static PdfDictionary Filtered(PdfEncryption encryption, int version, int revision, int lengthBits, string method, int filterLength)
    {
        var onlyFiles = encryption.EmbeddedFilesOnly;
        var filter = new PdfDictionary().Set("CFM", method).Set("AuthEvent", onlyFiles ? "EFOpen" : "DocOpen").Set("Length", filterLength);
        var encrypt = new PdfDictionary()
            .Set("Filter", "Standard")
            .Set("V", version)
            .Set("R", revision)
            .Set("Length", lengthBits)
            .Set("CF", new PdfDictionary().Set("StdCF", filter))
            .Set("StmF", onlyFiles ? "Identity" : "StdCF")
            .Set("StrF", onlyFiles ? "Identity" : "StdCF")
            .Set("EncryptMetadata", encryption.EncryptMetadata ? PdfBoolean.True : PdfBoolean.False);
        if (onlyFiles)
            encrypt.Set("EFF", "StdCF");
        return encrypt;
    }

    /// <summary>The cryptor a new file is written with: everything under <paramref name="method" />, or the embedded files only.</summary>
    internal static PdfCryptor Cryptor(byte[] key, CryptMethod method, bool encryptMetadata, bool embeddedFilesOnly, int permissions)
    {
        var everything = embeddedFilesOnly ? CryptMethod.None : method;
        return new PdfCryptor(key, everything, everything, method, encryptMetadata) { Permissions = permissions, OpenedAsOwner = true };
    }

    private static byte[] AesNoPaddingEncrypt(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptCbc(data, new byte[16], PaddingMode.None);
    }
}
