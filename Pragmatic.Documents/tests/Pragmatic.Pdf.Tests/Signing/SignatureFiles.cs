using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using Pragmatic.Result;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     What the signing tests share: throwaway certificates, the signature's CMS and covered bytes cut out of a file by the test
///     itself (not by the library), and the framework's <see cref="SignedCms" /> as the independent verifier.
/// </summary>
internal static partial class SignatureFiles
{
    public static readonly DateTimeOffset Noon = new(2026, 10, 18, 12, 0, 0, TimeSpan.Zero);

    public static X509Certificate2 Rsa(string subject = "CN=Test Signer, O=Pragmatic", bool timestamping = false)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        if (timestamping)
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.8")], critical: true));
        return Exportable(request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1)));
    }

    public static X509Certificate2 Ecdsa(string subject = "CN=Curve Signer")
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, ecdsa, HashAlgorithmName.SHA256);
        return Exportable(request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1)));
    }

    // A key made in memory is ephemeral on Windows; through PFX it becomes one that signs on every platform.
    private static X509Certificate2 Exportable(X509Certificate2 certificate)
    {
        using (certificate)
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>The nth signature's byte range, read from the file's text with a pattern of the test's own.</summary>
    public static long[] ByteRange(byte[] pdf, int index = 0)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var match = RangePattern().Matches(text)[index];
        return [.. Enumerable.Range(1, 4).Select(i => long.Parse(match.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture))];
    }

    /// <summary>The bytes the nth signature covers.</summary>
    public static byte[] Covered(byte[] pdf, int index = 0)
    {
        var r = ByteRange(pdf, index);
        return [.. pdf.AsSpan(0, (int)r[1]), .. pdf.AsSpan((int)r[2], (int)r[3])];
    }

    /// <summary>The nth signature's CMS: the hex string between the two covered ranges, up to the DER's own length.</summary>
    public static byte[] Cms(byte[] pdf, int index = 0)
    {
        var r = ByteRange(pdf, index);
        var hex = Encoding.ASCII.GetString(pdf, (int)r[1] + 1, (int)(r[2] - r[1] - 2));
        var room = Convert.FromHexString(hex);
        AsnDecoder.ReadEncodedValue(room, AsnEncodingRules.BER, out _, out _, out var length);
        return room[..length];
    }

    /// <summary>The framework's verdict on the nth signature: it throws unless the signature verifies over the covered bytes.</summary>
    public static SignedCms VerifyWithSignedCms(byte[] pdf, int index = 0)
    {
        var cms = new SignedCms(new ContentInfo(Covered(pdf, index)), detached: true);
        cms.Decode(Cms(pdf, index));
        cms.CheckSignature(verifySignatureOnly: true);
        return cms;
    }

    public static void Signed(VoidResult<PdfSignatureError, PdfReadError> result)
    {
        Assert.False(result.TryGetError1(out var signature), signature?.Reason);
        Assert.False(result.TryGetError2(out var read), read?.Reason);
    }

    public static PdfPreparedSignature Prepared(Result<PdfPreparedSignature, PdfSignatureError, PdfReadError> result)
    {
        Assert.False(result.TryGetError1(out var signature), signature?.Reason);
        Assert.False(result.TryGetError2(out var read), read?.Reason);
        Assert.True(result.TryGetValue(out var prepared));
        return prepared;
    }

    public static PdfSignatureError Refused(VoidResult<PdfSignatureError, PdfReadError> result)
    {
        Assert.False(result.TryGetError2(out var read), read?.Reason);
        Assert.True(result.TryGetError1(out var error), "the signing was not refused");
        return error;
    }

    [GeneratedRegex(@"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]")]
    private static partial Regex RangePattern();
}
