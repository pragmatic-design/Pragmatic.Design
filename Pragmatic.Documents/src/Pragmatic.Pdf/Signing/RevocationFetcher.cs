using System.Security.Cryptography.X509Certificates;

namespace Pragmatic.Pdf.Signing;

/// <summary>
///     Revocation data fetched for a certificate from the endpoints it names: each OCSP responder first, then each distribution
///     point; the first answer that speaks for it, signed by its issuer or a responder the issuer certified, is kept. What each
///     endpoint failed with is kept too, for the message that says why nothing came.
/// </summary>
internal static class RevocationFetcher
{
    /// <returns>The DER of the response or list, and whether it is an OCSP response; or null and why.</returns>
    public static (byte[]? Data, bool Ocsp, string? Why) Fetch(IPdfRevocationSource source, X509Certificate2 certificate, X509Certificate2 issuer)
    {
        var failures = new List<string>();
        foreach (var responder in CertificateEndpoints.Responders(certificate))
        {
            try
            {
                var answer = source.FetchOcsp(responder, OcspRequest.For(certificate, issuer));
                if (OcspResponse.Read(answer)?.About(certificate, issuer) is not null)
                    return (answer, true, null);
                failures.Add($"{responder} gave no response signed for it");
            }
            catch (HttpRequestException e)
            {
                failures.Add($"{responder}: {e.Message}");
            }
        }

        foreach (var location in CertificateEndpoints.Lists(certificate))
        {
            try
            {
                var list = source.FetchCrl(location);
                if (RevocationList.Read(list)?.IsFrom(issuer) == true)
                    return (list, false, null);
                failures.Add($"{location} gave no list its issuer signed");
            }
            catch (HttpRequestException e)
            {
                failures.Add($"{location}: {e.Message}");
            }
        }

        return (null, false, failures.Count == 0 ? "it names no OCSP responder and no distribution point" : string.Join("; ", failures));
    }
}
