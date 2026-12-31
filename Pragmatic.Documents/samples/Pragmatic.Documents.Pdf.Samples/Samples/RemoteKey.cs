using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Pragmatic.Pdf;

namespace Pragmatic.Documents.Pdf.Samples.Samples;

/// <summary>A key that stays inside this class: it signs hashes and never hands the key out, as a token does.</summary>
internal sealed class RemoteKey : IPdfSignatureProvider, IDisposable
{
    private readonly RSA _key = RSA.Create(2048);

    public RemoteKey(string subject)
    {
        var request = new CertificateRequest(subject, _key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        using var withKey = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        Certificate = X509CertificateLoader.LoadCertificate(withKey.RawData); // the public part only
    }

    public X509Certificate2 Certificate { get; }

    public int Requests { get; private set; }

    public byte[] SignHash(byte[] hash)
    {
        Requests++;
        return _key.SignHash(hash, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    }

    public void Dispose()
    {
        _key.Dispose();
        Certificate.Dispose();
    }
}
