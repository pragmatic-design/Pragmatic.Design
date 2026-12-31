using System.Security.Cryptography.X509Certificates;
using Org.BouncyCastle.Ocsp;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     Endpoints in the test: an OCSP responder that decodes each request with BouncyCastle and answers, signed by the issuer,
///     for the certificate it names; revocation lists by address. Every call is recorded, and an endpoint can be made to fail.
/// </summary>
internal sealed class TestRevocationSource(X509Certificate2 issuer, DateTimeOffset thisUpdate, params X509Certificate2[] known) : IPdfRevocationSource
{
    private readonly Dictionary<Uri, byte[]> _crls = [];

    public List<string> Calls { get; } = [];

    public bool OcspUnreachable { get; init; }

    public TestRevocationSource Publishing(Uri location, byte[] crl)
    {
        _crls[location] = crl;
        return this;
    }

    public byte[] FetchCrl(Uri location)
    {
        Calls.Add("CRL " + location.AbsoluteUri);
        return _crls.TryGetValue(location, out var crl) ? crl : throw new HttpRequestException($"Nothing published at {location}.");
    }

    public byte[] FetchOcsp(Uri responder, byte[] request)
    {
        Calls.Add("OCSP " + responder.AbsoluteUri);
        if (OcspUnreachable)
            throw new HttpRequestException("No route to the responder.");
        var id = Assert.Single(new OcspReq(request).GetRequestList()).GetCertID();
        var certificate = known.Single(c => new Org.BouncyCastle.Math.BigInteger(1, c.SerialNumberBytes.ToArray()).Equals(id.SerialNumber));
        Assert.True(id.MatchesIssuer(new Org.BouncyCastle.X509.X509CertificateParser().ReadCertificate(issuer.RawData)), "the request names another issuer");
        return TestPki.Ocsp(certificate, issuer, issuer, thisUpdate, thisUpdate.AddDays(7));
    }
}
