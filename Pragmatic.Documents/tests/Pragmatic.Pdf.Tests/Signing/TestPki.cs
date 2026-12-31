using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Org.BouncyCastle.Crypto.Operators;
using Org.BouncyCastle.Ocsp;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;
using BcCertificate = Org.BouncyCastle.X509.X509Certificate;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     A certification authority of the test's own: certificates issued with the framework's <see cref="CertificateRequest" />,
///     revocation lists with its <see cref="CertificateRevocationListBuilder" />, and OCSP responses with BouncyCastle, which
///     .NET cannot build. None of it is the library's code, so the verifier reads what another writer wrote.
/// </summary>
internal static class TestPki
{
    public static readonly DateTimeOffset LongAgo = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    public static readonly DateTimeOffset FarAhead = new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The OCSP-signing extended key usage (RFC 6960 §4.2.2.2).</summary>
    public const string OcspSigning = "1.3.6.1.5.5.7.3.9";

    public static X509Certificate2 Root(string subject = "CN=Test Root CA, O=Pragmatic")
        => Issue(subject, issuer: null, ca: true, LongAgo, FarAhead);

    /// <summary>A certificate issued by <paramref name="issuer" /> (self-signed when null), with its private key.</summary>
    public static X509Certificate2 Issue(string subject, X509Certificate2? issuer, bool ca = false, DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null, params string[] usages)
        => Issue(subject, issuer, serial: null, ca, notBefore, notAfter, usages);

    /// <summary>A certificate as the other overload issues it, with the serial number given, big-endian; nine random positive bytes when null.</summary>
    public static X509Certificate2 Issue(string subject, X509Certificate2? issuer, byte[]? serial, bool ca = false, DateTimeOffset? notBefore = null, DateTimeOffset? notAfter = null, params string[] usages)
        => Issue(subject, issuer, serial, ca, notBefore, notAfter, extensions: [], usages);

    /// <summary>
    ///     A certificate that names where its revocation data is: the OCSP responder in its authority information access, the
    ///     revocation list in its distribution points.
    /// </summary>
    public static X509Certificate2 IssueWithEndpoints(string subject, X509Certificate2 issuer, Uri ocsp, Uri crl, params string[] usages)
        => Issue(subject, issuer, serial: null, ca: false, notBefore: null, notAfter: null,
            [new X509AuthorityInformationAccessExtension([ocsp.AbsoluteUri], null), CertificateRevocationListBuilder.BuildCrlDistributionPointExtension([crl.AbsoluteUri])],
            usages);

    private static X509Certificate2 Issue(string subject, X509Certificate2? issuer, byte[]? serial, bool ca, DateTimeOffset? notBefore, DateTimeOffset? notAfter, X509Extension[] extensions, string[] usages)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(ca, false, 0, ca));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            ca ? X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign | X509KeyUsageFlags.DigitalSignature
                : X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation,
            critical: true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        if (usages.Length > 0)
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([.. usages.Select(u => new Oid(u))], critical: true));
        foreach (var extension in extensions)
            request.CertificateExtensions.Add(extension);
        var from = notBefore ?? LongAgo.AddDays(1);
        var to = notAfter ?? FarAhead.AddDays(-1);
        if (issuer is null)
            return Exportable(request.CreateSelfSigned(from, to));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        if (serial is null)
        {
            serial = RandomNumberGenerator.GetBytes(9);
            serial[0] &= 0x7F;
        }

        using var issued = request.Create(issuer, from, to, serial);
        return Exportable(issued.CopyWithPrivateKey(key));
    }

    /// <summary>A revocation list <paramref name="issuer" /> signs, listing each certificate with the time it was revoked.</summary>
    public static byte[] Crl(X509Certificate2 issuer, DateTimeOffset thisUpdate, DateTimeOffset nextUpdate, params (X509Certificate2 Certificate, DateTimeOffset At)[] revoked)
    {
        var builder = new CertificateRevocationListBuilder();
        foreach (var (certificate, at) in revoked)
            builder.AddEntry(certificate, at, X509RevocationReason.KeyCompromise);
        return builder.Build(issuer, BigInteger.One, nextUpdate, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1, thisUpdate);
    }

    /// <summary>
    ///     A delta list's entry taking <paramref name="certificate" /> off the list (reason <c>removeFromCRL</c>), which the
    ///     framework's builder refuses to write: BouncyCastle writes it.
    /// </summary>
    public static byte[] CrlRemoving(X509Certificate2 issuer, DateTimeOffset thisUpdate, DateTimeOffset nextUpdate, X509Certificate2 certificate, DateTimeOffset at)
    {
        var generator = new X509V2CrlGenerator();
        generator.SetIssuerDN(Bc(issuer).SubjectDN);
        generator.SetThisUpdate(thisUpdate.UtcDateTime);
        generator.SetNextUpdate(nextUpdate.UtcDateTime);
        generator.AddCrlEntry(Bc(certificate).SerialNumber, at.UtcDateTime, 8); // removeFromCRL
        using var rsa = issuer.GetRSAPrivateKey()!;
        return generator.Generate(new Asn1SignatureFactory("SHA256WITHRSA", DotNetUtilities.GetRsaKeyPair(rsa).Private)).GetEncoded();
    }

    /// <summary>
    ///     An OCSP response about <paramref name="certificate" />, signed by <paramref name="responder" />: good when
    ///     <paramref name="revokedAt" /> is null, revoked at that time otherwise.
    /// </summary>
    public static byte[] Ocsp(X509Certificate2 certificate, X509Certificate2 issuer, X509Certificate2 responder, DateTimeOffset thisUpdate, DateTimeOffset? nextUpdate, DateTimeOffset? revokedAt = null)
    {
        var bcResponder = Bc(responder);
        var id = new CertificateID(CertificateID.DigestSha1, Bc(issuer), Bc(certificate).SerialNumber);
        var generator = new BasicOcspRespGenerator(new RespID(bcResponder.SubjectDN));
        CertificateStatus? status = revokedAt is { } at ? new RevokedStatus(at.UtcDateTime, 1) : CertificateStatus.Good;
        generator.AddResponse(id, status, thisUpdate.UtcDateTime, nextUpdate?.UtcDateTime, null);
        using var rsa = responder.GetRSAPrivateKey()!;
        var key = DotNetUtilities.GetRsaKeyPair(rsa).Private;
        var basic = generator.Generate(new Asn1SignatureFactory("SHA256WITHRSA", key), [bcResponder], thisUpdate.UtcDateTime);
        return new OCSPRespGenerator().Generate(OCSPRespGenerator.Successful, basic).GetEncoded();
    }

    private static BcCertificate Bc(X509Certificate2 certificate) => new X509CertificateParser().ReadCertificate(certificate.RawData);

    // A key made in memory is ephemeral on Windows; through PFX it becomes one that signs, and exports, on every platform.
    private static X509Certificate2 Exportable(X509Certificate2 certificate)
    {
        using (certificate)
            return X509CertificateLoader.LoadPkcs12(certificate.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }
}
