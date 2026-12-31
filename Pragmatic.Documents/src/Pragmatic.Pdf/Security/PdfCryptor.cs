using System.Security.Cryptography;
using Pragmatic.Pdf.Objects;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     The file key of an encrypted file and what it applies to: the crypt filter for strings, for streams and for embedded
///     files, whether the XMP metadata is encrypted, the named filters a stream may ask for. Both security handlers, the
///     password one and the certificate one, end in one of these; reading and writing go through it alike (algorithm 1 of ISO
///     32000-1, and AES-CBC with the IV first).
/// </summary>
internal sealed class PdfCryptor
{
    private readonly byte[] _key;
    private readonly CryptMethod _streams;
    private readonly CryptMethod _strings;
    private readonly CryptMethod _embedded;
    private readonly bool _encryptMetadata;
    private readonly IReadOnlyDictionary<string, CryptMethod> _named;

    public PdfCryptor(byte[] key, CryptMethod streams, CryptMethod strings, CryptMethod embedded, bool encryptMetadata, IReadOnlyDictionary<string, CryptMethod>? named = null)
    {
        _key = key;
        _streams = streams;
        _strings = strings;
        _embedded = embedded;
        _encryptMetadata = encryptMetadata;
        _named = named ?? new Dictionary<string, CryptMethod>();
    }

    /// <summary>The /P value, or the permissions a certificate's recipient was given: what the file lets its reader do.</summary>
    public int Permissions { get; init; } = -1;

    /// <summary>Whether the file was opened with its owner password, which allows everything whatever the permissions say.</summary>
    public bool OpenedAsOwner { get; init; }

    /// <summary>
    ///     Whether the reader may write the file without this encryption, or under a key of their own: a copy like that allows
    ///     everything, so the owner may, and anyone else only when the file already allowed everything.
    /// </summary>
    public bool AllowsEverything => OpenedAsOwner || ((PdfPermissions)Permissions & PdfPermissions.All) == PdfPermissions.All;

    public byte[] DecryptString(byte[] data, PdfReference owner) => Decrypt(data, owner, _strings);

    public byte[] DecryptStream(ReadOnlySpan<byte> data, PdfReference owner, PdfDictionary dictionary)
        => Decrypt(data.ToArray(), owner, StreamMethod(dictionary));

    public byte[] EncryptString(byte[] data, PdfReference owner) => Encrypt(data, owner, _strings);

    public byte[] EncryptStream(ReadOnlySpan<byte> data, PdfReference owner, PdfDictionary dictionary)
        => Encrypt(data.ToArray(), owner, StreamMethod(dictionary));

    /// <summary>
    ///     The method for one stream: the one its own <c>/Crypt</c> filter names (§7.4.10), none for the XMP metadata when it is
    ///     left in the clear, the embedded-file filter for an embedded file, else the stream filter.
    /// </summary>
    private CryptMethod StreamMethod(PdfDictionary dictionary)
    {
        if (CryptFilterName(dictionary) is { } name)
            return name == "Identity" ? CryptMethod.None : _named.GetValueOrDefault(name, _streams);
        return (dictionary["Type"] as PdfName)?.Value switch
        {
            "Metadata" when !_encryptMetadata => CryptMethod.None,
            "EmbeddedFile" => _embedded,
            _ => _streams,
        };
    }

    /// <summary>The name a stream's first filter gives when that filter is <c>/Crypt</c>: Identity when it names none; null with no such filter.</summary>
    private static string? CryptFilterName(PdfDictionary dictionary)
    {
        string filter;
        PdfDictionary? parameters;
        if (dictionary["Filter"] is PdfName single)
        {
            filter = single.Value;
            parameters = dictionary["DecodeParms"] as PdfDictionary;
        }
        else if (dictionary["Filter"] is PdfArray { Count: > 0 } filters && filters[0] is PdfName first)
        {
            filter = first.Value;
            parameters = dictionary["DecodeParms"] is PdfArray { Count: > 0 } all ? all[0] as PdfDictionary : null;
        }
        else
        {
            return null;
        }

        if (filter != "Crypt")
            return null;
        return (parameters?["Name"] as PdfName)?.Value ?? "Identity";
    }

    private byte[] Decrypt(byte[] data, PdfReference owner, CryptMethod method) => method switch
    {
        CryptMethod.None => data,
        CryptMethod.Rc4 => Rc4(ObjectKey(owner, aes: false), data),
        CryptMethod.AesV2 => AesCbcDecrypt(ObjectKey(owner, aes: true), data),
        _ => AesCbcDecrypt(_key, data),
    };

    private byte[] Encrypt(byte[] data, PdfReference owner, CryptMethod method) => method switch
    {
        CryptMethod.None => data,
        CryptMethod.Rc4 => Rc4(ObjectKey(owner, aes: false), data),
        CryptMethod.AesV2 => AesCbcEncrypt(ObjectKey(owner, aes: true), data),
        _ => AesCbcEncrypt(_key, data),
    };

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

    private static byte[] AesCbcDecrypt(byte[] key, byte[] data)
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

    /// <summary>RC4, the stream cipher of the early revisions: a key schedule and a byte-wise XOR. Not in the BCL.</summary>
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
