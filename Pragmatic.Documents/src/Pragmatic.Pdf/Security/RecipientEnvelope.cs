using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf.Reading;
using Pragmatic.Pdf.Signing;

namespace Pragmatic.Pdf.Security;

/// <summary>
///     One entry of a public-key handler's <c>/Recipients</c>: a CMS EnvelopedData (RFC 5652 §6) whose content is the 20-byte
///     seed of the file key and the recipient's permissions, four bytes big-endian. Written with RSA PKCS#1 v1.5 key transport
///     and AES-256-CBC, as Acrobat and pyHanko write it; read with RSA PKCS#1 v1.5 or OAEP and AES or triple DES.
/// </summary>
internal static class RecipientEnvelope
{
    private const string EnvelopedData = "1.2.840.113549.1.7.3";
    private const string RsaOaep = "1.2.840.113549.1.1.7";
    private const string Aes128Cbc = "2.16.840.1.101.3.4.1.2";
    private const string Aes192Cbc = "2.16.840.1.101.3.4.1.22";
    private const string Aes256Cbc = "2.16.840.1.101.3.4.1.42";
    private const string TripleDesCbc = "1.2.840.113549.3.7";

    /// <summary>The envelope of <paramref name="seed" /> and <paramref name="permissions" /> for one certificate.</summary>
    public static byte[] Seal(byte[] seed, int permissions, X509Certificate2 recipient)
    {
        byte[] content = [.. seed, (byte)(permissions >> 24), (byte)(permissions >> 16), (byte)(permissions >> 8), (byte)permissions];
        var contentKey = RandomNumberGenerator.GetBytes(32);
        var iv = RandomNumberGenerator.GetBytes(16);
        byte[] encrypted;
        using (var aes = Aes.Create())
        {
            aes.Key = contentKey;
            encrypted = aes.EncryptCbc(content, iv, PaddingMode.PKCS7);
        }

        using var rsa = recipient.GetRSAPublicKey() ?? throw new ArgumentException($"The certificate of {recipient.Subject} has no RSA public key.", nameof(recipient));
        var wrapped = rsa.Encrypt(contentKey, RSAEncryptionPadding.Pkcs1);

        var writer = new AsnWriter(AsnEncodingRules.DER);
        using (writer.PushSequence())
        {
            writer.WriteObjectIdentifier(EnvelopedData);
            using (writer.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)))
            using (writer.PushSequence())
            {
                writer.WriteInteger(0);
                using (writer.PushSetOf())
                using (writer.PushSequence())
                {
                    writer.WriteInteger(0);
                    using (writer.PushSequence())
                    {
                        writer.WriteEncodedValue(recipient.IssuerName.RawData);
                        writer.WriteInteger(recipient.SerialNumberBytes.Span);
                    }

                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(CmsOids.RsaEncryption);
                        writer.WriteNull();
                    }

                    writer.WriteOctetString(wrapped);
                }

                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier(CmsOids.Data);
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier(Aes256Cbc);
                        writer.WriteOctetString(iv);
                    }

                    writer.WriteOctetString(encrypted, new Asn1Tag(TagClass.ContextSpecific, 0));
                }
            }
        }

        return writer.Encode();
    }

    /// <summary>
    ///     The seed and the permissions <paramref name="certificate" /> unwraps from <paramref name="envelope" />; null when it is
    ///     not one of the envelope's recipients. Throws a read exception for an envelope it cannot read.
    /// </summary>
    public static (byte[] Seed, int? Permissions)? Open(ReadOnlyMemory<byte> envelope, X509Certificate2 certificate, RSA key)
    {
        try
        {
            var contentInfo = new AsnReader(envelope, AsnEncodingRules.BER).ReadSequence();
            if (contentInfo.ReadObjectIdentifier() != EnvelopedData)
                throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, "A recipient of the file is not a CMS EnvelopedData.");
            var enveloped = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true)).ReadSequence();
            enveloped.ReadInteger();
            if (enveloped.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
                enveloped.ReadEncodedValue(); // originatorInfo
            var wrapped = WrappedKeyFor(enveloped.ReadSetOf(), certificate);
            if (wrapped is null)
                return null;

            var contentKey = Unwrap(key, wrapped.Value.Key, wrapped.Value.Algorithm);
            var encryptedContent = enveloped.ReadSequence();
            encryptedContent.ReadObjectIdentifier();
            var algorithm = encryptedContent.ReadSequence();
            var cipher = algorithm.ReadObjectIdentifier();
            var iv = algorithm.ReadOctetString();
            var encrypted = encryptedContent.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 0));
            var content = Decrypt(cipher, contentKey, iv, encrypted);
            if (content.Length < 20)
                throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, "A recipient's envelope holds fewer than the 20 bytes of the seed.");
            int? permissions = content.Length >= 24 ? content[20] << 24 | content[21] << 16 | content[22] << 8 | content[23] : null;
            return (content[..20], permissions);
        }
        catch (AsnContentException e)
        {
            throw new PdfReadException(PdfOpenFailure.Damaged, $"A recipient of the file is not well-formed DER: {e.Message}");
        }
        catch (CryptographicException e)
        {
            throw new PdfReadException(PdfOpenFailure.NotARecipient, $"The certificate's key does not unwrap the file key: {e.Message}");
        }
    }

    /// <summary>The wrapped key of the key-transport recipient that names <paramref name="certificate" />, with its algorithm.</summary>
    private static (byte[] Key, AsnReader Algorithm)? WrappedKeyFor(AsnReader recipients, X509Certificate2 certificate)
    {
        var serial = X509Values.Serial(certificate);
        var subjectKeyId = certificate.Extensions.OfType<X509SubjectKeyIdentifierExtension>().FirstOrDefault()?.SubjectKeyIdentifierBytes;
        while (recipients.HasData)
        {
            if (recipients.PeekTag() != Asn1Tag.Sequence)
            {
                recipients.ReadEncodedValue(); // key agreement, key encryption key, password: not for an RSA certificate
                continue;
            }

            var info = recipients.ReadSequence();
            info.ReadInteger();
            bool matches;
            if (info.PeekTag() == Asn1Tag.Sequence)
            {
                var issuerAndSerial = info.ReadSequence();
                var issuer = issuerAndSerial.ReadEncodedValue();
                var number = issuerAndSerial.ReadIntegerBytes();
                matches = issuer.Span.SequenceEqual(certificate.IssuerName.RawData) && X509Values.Serial(number.Span) == serial;
            }
            else
            {
                var identifier = info.ReadOctetString(new Asn1Tag(TagClass.ContextSpecific, 0));
                matches = subjectKeyId is { } id && identifier.AsSpan().SequenceEqual(id.Span);
            }

            var algorithm = info.ReadSequence();
            var wrapped = info.ReadOctetString();
            if (matches)
                return (wrapped, algorithm);
        }

        return null;
    }

    private static byte[] Unwrap(RSA key, byte[] wrapped, AsnReader algorithm)
    {
        var oid = algorithm.ReadObjectIdentifier();
        if (oid == CmsOids.RsaEncryption)
            return key.Decrypt(wrapped, RSAEncryptionPadding.Pkcs1);
        if (oid != RsaOaep)
            throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"A recipient's key is wrapped with {oid}, which this library does not unwrap: RSA PKCS#1 v1.5 and OAEP only.");

        // RSAES-OAEP-params: the hash in [0], SHA-1 when absent.
        var hash = HashAlgorithmName.SHA1;
        if (algorithm.HasData && algorithm.PeekTag() == Asn1Tag.Sequence)
        {
            var parameters = algorithm.ReadSequence();
            if (parameters.HasData && parameters.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                var hashAlgorithm = parameters.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence().ReadObjectIdentifier();
                hash = CmsOids.Digest(hashAlgorithm) ?? throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"A recipient's OAEP hash {hashAlgorithm} is not one this library computes.");
            }
        }

        return key.Decrypt(wrapped, RSAEncryptionPadding.CreateOaep(hash));
    }

    private static byte[] Decrypt(string cipher, byte[] key, byte[] iv, byte[] data)
    {
        using SymmetricAlgorithm algorithm = cipher switch
        {
            Aes128Cbc or Aes192Cbc or Aes256Cbc => Aes.Create(),
            TripleDesCbc => TripleDES.Create(),
            _ => throw new PdfReadException(PdfOpenFailure.UnsupportedSecurity, $"A recipient's envelope is encrypted with {cipher}, which this library does not decrypt: AES and triple DES only."),
        };
        algorithm.Key = key;
        return algorithm.DecryptCbc(data, iv, PaddingMode.PKCS7);
    }
}
