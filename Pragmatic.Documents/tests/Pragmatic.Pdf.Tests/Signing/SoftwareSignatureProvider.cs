using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     A key held in software behind <see cref="IPdfSignatureProvider" />, the way an HSM or a smart card answers: it is given
///     the hash and returns the raw signature, ECDSA as IEEE P1363 (r ‖ s), which is what PKCS#11 tokens return.
/// </summary>
internal sealed class SoftwareSignatureProvider(X509Certificate2 withKey) : IPdfSignatureProvider
{
    public X509Certificate2 Certificate { get; } = X509CertificateLoader.LoadCertificate(withKey.RawData);

    public int Calls { get; private set; }

    public bool Garbage { get; init; }

    public byte[] SignHash(byte[] hash)
    {
        Calls++;
        Assert.Equal(32, hash.Length);
        if (Garbage)
            return new byte[256];
        using var rsa = withKey.GetRSAPrivateKey();
        if (rsa is not null)
            return rsa.SignHash(hash, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var ecdsa = withKey.GetECDsaPrivateKey()!;
        return ecdsa.SignHash(hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }
}
