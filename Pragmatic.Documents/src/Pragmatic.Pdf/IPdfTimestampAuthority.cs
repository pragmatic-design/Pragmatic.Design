namespace Pragmatic.Pdf;

/// <summary>
///     A time-stamping authority (RFC 3161): answers a time-stamp request over a signature with a token that attests the
///     signature existed at a time. <see cref="HttpTimestampAuthority" /> reaches one over HTTP; a test, or a service of your
///     own, can answer in process.
/// </summary>
public interface IPdfTimestampAuthority
{
    /// <summary>The DER <c>TimeStampResp</c> for the DER <c>TimeStampReq</c> given.</summary>
    /// <param name="request">The request, as RFC 3161 §2.4.1 encodes it.</param>
    /// <returns>The response, as RFC 3161 §2.4.2 encodes it.</returns>
    /// <exception cref="HttpRequestException">The authority could not be reached, or answered with an HTTP error.</exception>
    byte[] RequestTimestamp(byte[] request);
}
