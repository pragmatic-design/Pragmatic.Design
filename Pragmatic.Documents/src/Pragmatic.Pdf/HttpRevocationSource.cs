using System.Globalization;
using System.Net.Http.Headers;

namespace Pragmatic.Pdf;

/// <summary>
///     Revocation data fetched over HTTP: a list by GET from its distribution point, an OCSP response by POST to the responder
///     (RFC 6960 Appendix A.1). Each request waits at most <see cref="Timeout" />.
/// </summary>
public sealed class HttpRevocationSource : IPdfRevocationSource
{
    private static readonly HttpClient Shared = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
    private readonly HttpClient _client;

    /// <param name="client">The client to send the requests with; one shared by every source when null.</param>
    /// <param name="timeout">How long one request may take; 10 seconds when null.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="timeout" /> is not positive.</exception>
    public HttpRevocationSource(HttpClient? client = null, TimeSpan? timeout = null)
    {
        Timeout = timeout ?? TimeSpan.FromSeconds(10);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(Timeout, TimeSpan.Zero, nameof(timeout));
        _client = client ?? Shared;
    }

    /// <summary>How long one request may take before it fails.</summary>
    public TimeSpan Timeout { get; }

    /// <inheritdoc />
    /// <remarks>The call blocks until the list arrives, at most <see cref="Timeout" />.</remarks>
    public byte[] FetchCrl(Uri location)
    {
        ArgumentNullException.ThrowIfNull(location);
        using var message = new HttpRequestMessage(HttpMethod.Get, location);
        return Send(message, location);
    }

    /// <inheritdoc />
    /// <remarks>The call blocks until the responder answers, at most <see cref="Timeout" />.</remarks>
    public byte[] FetchOcsp(Uri responder, byte[] request)
    {
        ArgumentNullException.ThrowIfNull(responder);
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, responder) { Content = new ByteArrayContent(request) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/ocsp-request");
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/ocsp-response"));
        return Send(message, responder);
    }

    private byte[] Send(HttpRequestMessage message, Uri target)
    {
        using var deadline = new CancellationTokenSource(Timeout);
        try
        {
            using var response = _client.Send(message, deadline.Token);
            response.EnsureSuccessStatusCode();
            using var stream = response.Content.ReadAsStream(deadline.Token);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (OperationCanceledException e) when (deadline.IsCancellationRequested)
        {
            throw new HttpRequestException(
                string.Create(CultureInfo.InvariantCulture, $"{target} did not answer within {Timeout.TotalSeconds:0.###} seconds."), e);
        }
    }
}
