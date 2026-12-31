using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Tests.Security;

/// <summary>
///     Certificates a file is encrypted for: self-signed RSA keys with the key-encipherment usage a recipient needs (pyHanko
///     refuses a certificate without it), issued with the framework's <see cref="CertificateRequest" />.
/// </summary>
internal static class TestRecipients
{
    /// <summary>A recipient's certificate with its private key, exportable on every platform.</summary>
    public static X509Certificate2 Issue(string subject)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyEncipherment | X509KeyUsageFlags.DigitalSignature, critical: true));
        using var created = request.CreateSelfSigned(new DateTimeOffset(2020, 1, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2039, 12, 31, 0, 0, 0, TimeSpan.Zero));
        // A key made in memory is ephemeral on Windows; through PFX it becomes one that decrypts, and exports, everywhere.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>The certificate alone, without its key: what the sender has.</summary>
    public static X509Certificate2 PublicPart(X509Certificate2 certificate) => X509CertificateLoader.LoadCertificate(certificate.RawData);
}
