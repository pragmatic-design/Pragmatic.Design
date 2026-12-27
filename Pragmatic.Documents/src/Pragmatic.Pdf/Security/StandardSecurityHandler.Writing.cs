using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Security;

internal sealed partial class StandardSecurityHandler
{
    // Writing: a new AES-256 (revision 6) handler, and the encryption of strings and streams for any handler.

    /// <summary>
    ///     A handler for a new file, AES-256 revision 6 (ISO 32000-2 algorithms 8, 9 and 10): a random
    ///     file key, the user and owner entries from the passwords, the permissions sealed in /Perms.
    ///     Returns the handler and the /Encrypt dictionary to write, unencrypted, into the file.
    /// </summary>
    public static (StandardSecurityHandler Handler, PdfDictionary Encrypt) CreateAes256(string userPassword, string ownerPassword, int permissions)
    {
        var key = RandomNumberGenerator.GetBytes(32);
        var user = Encoding.UTF8.GetBytes(userPassword.Normalize(NormalizationForm.FormKC));
        var owner = Encoding.UTF8.GetBytes(ownerPassword.Normalize(NormalizationForm.FormKC));
        if (user.Length > 127)
            user = user[..127];
        if (owner.Length > 127)
            owner = owner[..127];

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
        perms[8] = (byte)'T';
        perms[9] = (byte)'a';
        perms[10] = (byte)'d';
        perms[11] = (byte)'b';
        RandomNumberGenerator.Fill(perms.AsSpan(12, 4));
        using (var aes = Aes.Create())
        {
            aes.Key = key;
            perms = aes.EncryptEcb(perms, PaddingMode.None);
        }

        var encrypt = new PdfDictionary()
            .Set("Filter", "Standard")
            .Set("V", 5)
            .Set("R", 6)
            .Set("Length", 256)
            .Set("CF", new PdfDictionary().Set("StdCF", new PdfDictionary().Set("CFM", "AESV3").Set("AuthEvent", "DocOpen").Set("Length", 32)))
            .Set("StmF", "StdCF")
            .Set("StrF", "StdCF")
            .Set("O", new PdfString(o))
            .Set("U", new PdfString(u))
            .Set("OE", new PdfString(oe))
            .Set("UE", new PdfString(ue))
            .Set("P", permissions)
            .Set("Perms", new PdfString(perms))
            .Set("EncryptMetadata", PdfBoolean.True);
        return (new StandardSecurityHandler(key, CryptMethod.AesV3, CryptMethod.AesV3) { Permissions = permissions }, encrypt);
    }

    private static byte[] AesNoPaddingEncrypt(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.EncryptCbc(data, new byte[16], PaddingMode.None);
    }

    public byte[] EncryptString(byte[] data, PdfReference owner) => Encrypt(data, owner, _strings);

    public byte[] EncryptStream(ReadOnlySpan<byte> data, PdfReference owner) => Encrypt(data.ToArray(), owner, _streams);

    private byte[] Encrypt(byte[] data, PdfReference owner, CryptMethod method)
    {
        switch (method)
        {
            case CryptMethod.None:
                return data;
            case CryptMethod.Rc4:
                return Rc4(ObjectKey(owner, aes: false), data);
            case CryptMethod.AesV2:
                return AesCbcEncrypt(ObjectKey(owner, aes: true), data);
            default:
                return AesCbcEncrypt(_key, data);
        }
    }

    /// <summary>AES-CBC with a fresh random IV in front and PKCS#5 padding, as the crypt filters define it.</summary>
    private static byte[] AesCbcEncrypt(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        var iv = RandomNumberGenerator.GetBytes(16);
        var body = aes.EncryptCbc(data, iv, PaddingMode.PKCS7);
        var output = new byte[16 + body.Length];
        iv.CopyTo(output, 0);
        body.CopyTo(output, 16);
        return output;
    }
}
