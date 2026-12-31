namespace Pragmatic.Pdf;

/// <summary>
///     Where revocation data comes from when a certificate names its endpoints: a revocation list at a distribution point
///     (RFC 5280 §4.2.1.13) and an OCSP responder (RFC 6960). <see cref="HttpRevocationSource" /> reaches them over HTTP; a
///     test, an offline archive or a proxy of your own can answer instead.
/// </summary>
public interface IPdfRevocationSource
{
    /// <summary>The DER revocation list published at <paramref name="location" />.</summary>
    /// <param name="location">A distribution point the certificate names.</param>
    /// <returns>The list, as RFC 5280 §5 encodes it.</returns>
    /// <exception cref="HttpRequestException">The list could not be fetched.</exception>
    byte[] FetchCrl(Uri location);

    /// <summary>The DER <c>OCSPResponse</c> <paramref name="responder" /> gives for the DER <c>OCSPRequest</c>.</summary>
    /// <param name="responder">The responder the certificate names.</param>
    /// <param name="request">The request, as RFC 6960 §4.1.1 encodes it.</param>
    /// <returns>The response, as RFC 6960 §4.2.1 encodes it.</returns>
    /// <exception cref="HttpRequestException">The responder could not be reached, or answered with an HTTP error.</exception>
    byte[] FetchOcsp(Uri responder, byte[] request);
}
