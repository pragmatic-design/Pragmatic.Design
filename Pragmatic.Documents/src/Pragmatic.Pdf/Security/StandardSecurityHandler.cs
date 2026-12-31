using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     The standard security handler of ISO 32000-1 §7.6.3 and ISO 32000-2 §7.6.4: RC4 40 to 128 bits (revisions 2 and 3),
///     RC4 or AES-128 by crypt filters (revision 4), AES-256 (revisions 5 and 6). In reading the password is tried as the user
///     password, then as the owner's; what it opens is a <see cref="PdfCryptor" />. MD5, SHA-2 and AES are the BCL's.
/// </summary>
internal static partial class StandardSecurityHandler
{
    private static readonly byte[] Pad =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    public static PdfCryptor Open(PdfDocumentReader document, PdfDictionary encrypt, byte[] firstId, string password)
    {
        var v = document.Get<PdfNumber>(encrypt, "V") is { } vn ? (int)vn.Value : 0;
        var r = document.Get<PdfNumber>(encrypt, "R") is { } rn ? (int)rn.Value : 2;
        var lengthBits = document.Get<PdfNumber>(encrypt, "Length") is { } ln ? (int)ln.Value : 40;
        var o = document.Get<PdfString>(encrypt, "O")?.Bytes.ToArray() ?? throw new PdfReadException("The encryption dictionary has no /O.");
        var u = document.Get<PdfString>(encrypt, "U")?.Bytes.ToArray() ?? throw new PdfReadException("The encryption dictionary has no /U.");
        var p = document.Get<PdfNumber>(encrypt, "P") is { } pn ? (int)(long)pn.Value : -1;
        var encryptMetadata = document.Get<PdfBoolean>(encrypt, "EncryptMetadata")?.Value ?? true;
        var filters = CryptFilterSet.Read(document, encrypt, v, lengthBits, CryptMethod.Rc4);

        (byte[] Key, bool Owner)? opened;
        if (r >= 5)
        {
            var oe = document.Get<PdfString>(encrypt, "OE")?.Bytes.ToArray() ?? throw new PdfReadException("Revision 5/6 encryption without /OE.");
            var ue = document.Get<PdfString>(encrypt, "UE")?.Bytes.ToArray() ?? throw new PdfReadException("Revision 5/6 encryption without /UE.");
            opened = KeyR6(r, password, o, u, oe, ue);
        }
        else
        {
            var lengthBytes = Math.Clamp(r == 2 ? 5 : filters.LengthBits / 8, 5, 16);
            opened = KeyLegacy(r, lengthBytes, password, o, u, p, firstId, encryptMetadata);
        }

        var (key, owner) = opened ?? throw new PdfReadException(PdfOpenFailure.WrongPassword, "The password does not open this file.");
        return new PdfCryptor(key, filters.Streams, filters.Strings, filters.Embedded, encryptMetadata, filters.Named) { Permissions = p, OpenedAsOwner = owner };
    }

    // Algorithms 2 to 5 of ISO 32000-1: the key from the user password, checked against /U; else from the owner password.

    private static (byte[] Key, bool Owner)? KeyLegacy(int r, int length, string password, byte[] o, byte[] u, int p, byte[] id, bool encryptMetadata)
    {
        var bytes = PasswordBytes(password);
        var key = ComputeKeyAlgorithm2(r, length, bytes, o, p, id, encryptMetadata);
        if (CheckUser(r, key, u, id))
            return (key, false);

        // As the owner password: algorithm 7 recovers the user password, then algorithm 2 again.
        var ownerKey = OwnerKey(r, length, bytes);
        var userPassword = (byte[])o.Clone();
        if (r == 2)
        {
            userPassword = PdfCryptor.Rc4(ownerKey, userPassword);
        }
        else
        {
            for (var i = 19; i >= 0; i--)
                userPassword = PdfCryptor.Rc4(XorKey(ownerKey, i), userPassword);
        }

        key = ComputeKeyAlgorithm2(r, length, userPassword, o, p, id, encryptMetadata);
        return CheckUser(r, key, u, id) ? (key, true) : null;
    }

    private static byte[] XorKey(byte[] key, int value)
    {
        var k = (byte[])key.Clone();
        for (var j = 0; j < k.Length; j++)
            k[j] ^= (byte)value;
        return k;
    }

    private static byte[] PasswordBytes(string password)
    {
        var bytes = Encoding.Latin1.GetBytes(password);
        var padded = new byte[32];
        var n = Math.Min(32, bytes.Length);
        bytes.AsSpan(0, n).CopyTo(padded);
        Pad.AsSpan(0, 32 - n).CopyTo(padded.AsSpan(n));
        return padded;
    }

    private static byte[] ComputeKeyAlgorithm2(int r, int length, byte[] paddedPassword, byte[] o, int p, byte[] id, bool encryptMetadata)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        md5.AppendData(paddedPassword.Length == 32 ? paddedPassword : PasswordBytes(Encoding.Latin1.GetString(paddedPassword)));
        md5.AppendData(o.AsSpan(0, Math.Min(32, o.Length)));
        md5.AppendData([(byte)p, (byte)(p >> 8), (byte)(p >> 16), (byte)(p >> 24)]);
        md5.AppendData(id);
        if (r >= 4 && !encryptMetadata)
            md5.AppendData([0xFF, 0xFF, 0xFF, 0xFF]);
        var hash = md5.GetHashAndReset();
        if (r >= 3)
        {
            for (var i = 0; i < 50; i++)
                hash = MD5.HashData(hash.AsSpan(0, length));
        }

        return hash.AsSpan(0, length).ToArray();
    }

    private static byte[] OwnerKey(int r, int length, byte[] paddedOwnerPassword)
    {
        var hash = MD5.HashData(paddedOwnerPassword);
        if (r >= 3)
        {
            for (var i = 0; i < 50; i++)
                hash = MD5.HashData(hash);
        }

        return hash.AsSpan(0, r == 2 ? 5 : length).ToArray();
    }

    private static bool CheckUser(int r, byte[] key, byte[] u, byte[] id)
    {
        if (r == 2)
            return PdfCryptor.Rc4(key, Pad).AsSpan().SequenceEqual(u.AsSpan(0, Math.Min(32, u.Length)));
        var value = UserCheckValue(key, id);
        return u.Length >= 16 && value.AsSpan(0, 16).SequenceEqual(u.AsSpan(0, 16));
    }

    /// <summary>Algorithm 5, its first 16 bytes: MD5 of the padding and the ID, RC4 under the key and nineteen variations of it.</summary>
    private static byte[] UserCheckValue(byte[] key, byte[] id)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        md5.AppendData(Pad);
        md5.AppendData(id);
        var value = PdfCryptor.Rc4(key, md5.GetHashAndReset());
        for (var i = 1; i <= 19; i++)
            value = PdfCryptor.Rc4(XorKey(key, i), value);
        return value;
    }

    // Revision 5 (Adobe extension level 3) and 6 (ISO 32000-2): SHA-256, or the 2.B hash, on the UTF-8 password prepared
    // with SASLprep. A password SASLprep refuses, or a file written by a tool that did not prepare it, is tried as given.

    private static (byte[] Key, bool Owner)? KeyR6(int r, string password, byte[] o, byte[] u, byte[] oe, byte[] ue)
    {
        if (u.Length < 48 || o.Length < 48)
            return null;
        var prepared = SaslPrep.TryPrepare(password);
        if (prepared is not null && KeyR6(r, R6PasswordBytes(prepared), o, u, oe, ue) is { } key)
            return key;
        return prepared == password ? null : KeyR6(r, R6PasswordBytes(password), o, u, oe, ue);
    }

    private static (byte[] Key, bool Owner)? KeyR6(int r, byte[] bytes, byte[] o, byte[] u, byte[] oe, byte[] ue)
    {
        // User password: hash(password + validation salt) == U[0..32].
        var userHash = HashR6(r, bytes, u.AsSpan(32, 8).ToArray(), []);
        if (userHash.AsSpan().SequenceEqual(u.AsSpan(0, 32)))
            return (AesNoPaddingDecrypt(HashR6(r, bytes, u.AsSpan(40, 8).ToArray(), []), ue), false);

        // Owner password: hash(password + validation salt + U[0..48]) == O[0..32].
        var u48 = u.AsSpan(0, 48).ToArray();
        var ownerHash = HashR6(r, bytes, o.AsSpan(32, 8).ToArray(), u48);
        if (ownerHash.AsSpan().SequenceEqual(o.AsSpan(0, 32)))
            return (AesNoPaddingDecrypt(HashR6(r, bytes, o.AsSpan(40, 8).ToArray(), u48), oe), true);

        return null;
    }

    /// <summary>The password's UTF-8 bytes, at most 127 of them.</summary>
    private static byte[] R6PasswordBytes(string password)
    {
        var bytes = Encoding.UTF8.GetBytes(password);
        return bytes.Length > 127 ? bytes[..127] : bytes;
    }

    /// <summary>SHA-256 for revision 5; for revision 6 the iterated hash of ISO 32000-2 algorithm 2.B.</summary>
    private static byte[] HashR6(int r, byte[] password, byte[] salt, byte[] userData)
    {
        var k = SHA256.HashData([.. password, .. salt, .. userData]);
        if (r == 5)
            return k;

        var i = 0;
        while (true)
        {
            var k1Length = (password.Length + k.Length + userData.Length) * 64;
            var k1 = new byte[k1Length];
            var position = 0;
            for (var j = 0; j < 64; j++)
            {
                password.CopyTo(k1, position);
                position += password.Length;
                k.CopyTo(k1, position);
                position += k.Length;
                userData.CopyTo(k1, position);
                position += userData.Length;
            }

            using var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.None;
            aes.Key = k.AsSpan(0, 16).ToArray();
            aes.IV = k.AsSpan(16, 16).ToArray();
            var e = aes.EncryptCbc(k1, aes.IV, PaddingMode.None);
            var sum = 0;
            for (var j = 0; j < 16; j++)
                sum += e[j];
            k = (sum % 3) switch
            {
                0 => SHA256.HashData(e),
                1 => SHA384.HashData(e),
                _ => SHA512.HashData(e),
            };
            i++;
            if (i >= 64 && e[^1] <= i - 32)
                break;
        }

        return k.AsSpan(0, 32).ToArray();
    }

    private static byte[] AesNoPaddingDecrypt(byte[] key, byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(data, new byte[16], PaddingMode.None);
    }
}
