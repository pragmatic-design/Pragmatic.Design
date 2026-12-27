using System.Security.Cryptography;
using System.Text;
using Pragmatic.Pdf.Objects;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     The standard security handler of ISO 32000-1 §7.6.3 and ISO 32000-2 §7.6.4 in reading: RC4 40
///     to 128 bits (revisions 2 and 3), RC4 or AES-128 by crypt filters (revision 4), AES-256
///     (revisions 5 and 6). The user password is tried first, then the same password as the owner's.
///     RC4 is not in the BCL and is implemented here; MD5, SHA-2 and AES are the BCL's.
/// </summary>
internal sealed partial class StandardSecurityHandler
{
    private static readonly byte[] Pad =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    private readonly byte[] _key;
    private readonly CryptMethod _streams;
    private readonly CryptMethod _strings;

    private enum CryptMethod
    {
        None,
        Rc4,
        AesV2,
        AesV3,
    }

    private StandardSecurityHandler(byte[] key, CryptMethod streams, CryptMethod strings)
    {
        _key = key;
        _streams = streams;
        _strings = strings;
    }

    public static StandardSecurityHandler Open(PdfDocumentReader document, PdfDictionary encrypt, byte[] firstId, string password)
    {
        var filter = document.Get<PdfName>(encrypt, "Filter")?.Value;
        if (filter != "Standard")
            throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"Encrypted with the /{filter} security handler, which needs a certificate or a plug-in; only /Standard is supported.");
        var v = document.Get<PdfNumber>(encrypt, "V") is { } vn ? (int)vn.Value : 0;
        var r = document.Get<PdfNumber>(encrypt, "R") is { } rn ? (int)rn.Value : 2;
        var lengthBits = document.Get<PdfNumber>(encrypt, "Length") is { } ln ? (int)ln.Value : 40;
        var o = document.Get<PdfString>(encrypt, "O")?.Bytes.ToArray() ?? throw new PdfReadException("The encryption dictionary has no /O.");
        var u = document.Get<PdfString>(encrypt, "U")?.Bytes.ToArray() ?? throw new PdfReadException("The encryption dictionary has no /U.");
        var p = document.Get<PdfNumber>(encrypt, "P") is { } pn ? (int)(long)pn.Value : -1;
        var encryptMetadata = document.Get<PdfBoolean>(encrypt, "EncryptMetadata")?.Value ?? true;

        var streams = CryptMethod.Rc4;
        var strings = CryptMethod.Rc4;
        if (v >= 4)
        {
            var filters = document.Get<PdfDictionary>(encrypt, "CF");
            streams = MethodOf(document, filters, document.Get<PdfName>(encrypt, "StmF")?.Value ?? "Identity", ref lengthBits);
            strings = MethodOf(document, filters, document.Get<PdfName>(encrypt, "StrF")?.Value ?? "Identity", ref lengthBits);
        }

        byte[] key;
        if (r >= 5)
        {
            var oe = document.Get<PdfString>(encrypt, "OE")?.Bytes.ToArray() ?? throw new PdfReadException("Revision 5/6 encryption without /OE.");
            var ue = document.Get<PdfString>(encrypt, "UE")?.Bytes.ToArray() ?? throw new PdfReadException("Revision 5/6 encryption without /UE.");
            key = KeyR6(r, password, o, u, oe, ue) ?? throw new PdfReadException(PdfOpenFailure.WrongPassword, "The password does not open this file.");
        }
        else
        {
            var lengthBytes = Math.Clamp(r == 2 ? 5 : lengthBits / 8, 5, 16);
            key = KeyLegacy(r, lengthBytes, password, o, u, p, firstId, encryptMetadata) ?? throw new PdfReadException(PdfOpenFailure.WrongPassword, "The password does not open this file.");
        }

        return new StandardSecurityHandler(key, streams, strings) { Permissions = p };
    }

    /// <summary>The /P value: what the user password allows, with the bits the standard reserves.</summary>
    public int Permissions { get; private init; } = -1;

    private static CryptMethod MethodOf(PdfDocumentReader document, PdfDictionary? filters, string name, ref int lengthBits)
    {
        if (name == "Identity")
            return CryptMethod.None;
        var filter = document.Get<PdfDictionary>(filters, name);
        var method = document.Get<PdfName>(filter, "CFM")?.Value ?? "None";
        if (document.Get<PdfNumber>(filter, "Length") is { } length)
            lengthBits = length.Value <= 40 ? (int)length.Value * 8 : (int)length.Value;
        return method switch
        {
            "V2" => CryptMethod.Rc4,
            "AESV2" => CryptMethod.AesV2,
            "AESV3" => CryptMethod.AesV3,
            "None" => CryptMethod.None,
            _ => throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"Unknown crypt filter method /{method}."),
        };
    }

    // Algorithms 2 to 5 of ISO 32000-1: the key from the user password, checked against /U; else from the owner password.

    private static byte[]? KeyLegacy(int r, int length, string password, byte[] o, byte[] u, int p, byte[] id, bool encryptMetadata)
    {
        var bytes = PasswordBytes(password);
        var key = ComputeKeyAlgorithm2(r, length, bytes, o, p, id, encryptMetadata);
        if (CheckUser(r, key, u, id))
            return key;

        // As the owner password: algorithm 7 recovers the user password, then algorithm 2 again.
        var ownerKey = OwnerKey(r, length, bytes);
        var userPassword = (byte[])o.Clone();
        if (r == 2)
        {
            userPassword = Rc4(ownerKey, userPassword);
        }
        else
        {
            for (var i = 19; i >= 0; i--)
            {
                var k = (byte[])ownerKey.Clone();
                for (var j = 0; j < k.Length; j++)
                    k[j] ^= (byte)i;
                userPassword = Rc4(k, userPassword);
            }
        }

        key = ComputeKeyAlgorithm2(r, length, userPassword, o, p, id, encryptMetadata);
        return CheckUser(r, key, u, id) ? key : null;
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
            return Rc4(key, Pad).AsSpan().SequenceEqual(u.AsSpan(0, Math.Min(32, u.Length)));
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        md5.AppendData(Pad);
        md5.AppendData(id);
        var value = Rc4(key, md5.GetHashAndReset());
        for (var i = 1; i <= 19; i++)
        {
            var k = (byte[])key.Clone();
            for (var j = 0; j < k.Length; j++)
                k[j] ^= (byte)i;
            value = Rc4(k, value);
        }

        return u.Length >= 16 && value.AsSpan(0, 16).SequenceEqual(u.AsSpan(0, 16));
    }

    // Revision 5 (Adobe extension level 3) and 6 (ISO 32000-2): SHA-256, or the 2.B hash, on the UTF-8 password.

    private static byte[]? KeyR6(int r, string password, byte[] o, byte[] u, byte[] oe, byte[] ue)
    {
        var bytes = Encoding.UTF8.GetBytes(password.Normalize(NormalizationForm.FormKC));
        if (bytes.Length > 127)
            bytes = bytes[..127];
        if (u.Length < 48 || o.Length < 48)
            return null;

        // User password: hash(password + validation salt) == U[0..32].
        var userHash = HashR6(r, bytes, u.AsSpan(32, 8).ToArray(), []);
        if (userHash.AsSpan().SequenceEqual(u.AsSpan(0, 32)))
        {
            var intermediate = HashR6(r, bytes, u.AsSpan(40, 8).ToArray(), []);
            return AesNoPaddingDecrypt(intermediate, ue);
        }

        // Owner password: hash(password + validation salt + U[0..48]) == O[0..32].
        var u48 = u.AsSpan(0, 48).ToArray();
        var ownerHash = HashR6(r, bytes, o.AsSpan(32, 8).ToArray(), u48);
        if (ownerHash.AsSpan().SequenceEqual(o.AsSpan(0, 32)))
        {
            var intermediate = HashR6(r, bytes, o.AsSpan(40, 8).ToArray(), u48);
            return AesNoPaddingDecrypt(intermediate, oe);
        }

        return null;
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

    // Decryption of strings and streams (algorithm 1 and AES-CBC with the IV first).

    public byte[] DecryptString(byte[] data, PdfReference owner) => Decrypt(data, owner, _strings);

    public byte[] DecryptStream(ReadOnlySpan<byte> data, PdfReference owner) => Decrypt(data.ToArray(), owner, _streams);

    private byte[] Decrypt(byte[] data, PdfReference owner, CryptMethod method)
    {
        switch (method)
        {
            case CryptMethod.None:
                return data;
            case CryptMethod.Rc4:
                return Rc4(ObjectKey(owner, aes: false), data);
            case CryptMethod.AesV2:
                return AesCbc(ObjectKey(owner, aes: true), data);
            default:
                return AesCbc(_key, data);
        }
    }

    /// <summary>Algorithm 1: the file key with the object number and generation mixed in (and "sAlT" for AES), hashed, trimmed.</summary>
    private byte[] ObjectKey(PdfReference owner, bool aes)
    {
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        md5.AppendData(_key);
        md5.AppendData([(byte)owner.Number, (byte)(owner.Number >> 8), (byte)(owner.Number >> 16), (byte)owner.Generation, (byte)(owner.Generation >> 8)]);
        if (aes)
            md5.AppendData([0x73, 0x41, 0x6C, 0x54]);
        var hash = md5.GetHashAndReset();
        var length = Math.Min(_key.Length + 5, 16);
        return hash.AsSpan(0, length).ToArray();
    }

    private static byte[] AesCbc(byte[] key, byte[] data)
    {
        if (data.Length < 16)
            return [];
        using var aes = Aes.Create();
        aes.Key = key;
        var iv = data.AsSpan(0, 16).ToArray();
        var body = data.AsSpan(16);
        var usable = body.Length - body.Length % 16;
        if (usable <= 0)
            return [];
        try
        {
            return aes.DecryptCbc(body[..usable], iv, PaddingMode.PKCS7);
        }
        catch (CryptographicException)
        {
            // Padding damaged: the blocks themselves still decrypt.
            return aes.DecryptCbc(body[..usable], iv, PaddingMode.None);
        }
    }

    /// <summary>RC4, the stream cipher of the early revisions: a key schedule and a byte-wise XOR.</summary>
    internal static byte[] Rc4(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        Span<byte> s = stackalloc byte[256];
        for (var i = 0; i < 256; i++)
            s[i] = (byte)i;
        var j = 0;
        for (var i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }

        var output = new byte[data.Length];
        var x = 0;
        var y = 0;
        for (var n = 0; n < data.Length; n++)
        {
            x = (x + 1) & 0xFF;
            y = (y + s[x]) & 0xFF;
            (s[x], s[y]) = (s[y], s[x]);
            output[n] = (byte)(data[n] ^ s[(s[x] + s[y]) & 0xFF]);
        }

        return output;
    }
}
