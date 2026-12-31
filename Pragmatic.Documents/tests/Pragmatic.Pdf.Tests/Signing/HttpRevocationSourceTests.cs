using System.Net;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>Revocation data over HTTP, against a handler of the test's own: nothing leaves the process.</summary>
public class HttpRevocationSourceTests
{
    private static readonly Uri ListAt = new("http://crl.test/root.crl");
    private static readonly Uri Responder = new("http://ocsp.test/");

    [Fact]
    public void A_list_is_fetched_by_get_from_its_distribution_point()
    {
        var handler = new Answering(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) });
        using var client = new HttpClient(handler);

        var crl = new HttpRevocationSource(client).FetchCrl(ListAt);

        Assert.Equal([1, 2, 3], crl);
        var request = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal(ListAt, request.Uri);
    }

    [Fact]
    public void An_ocsp_request_is_posted_to_the_responder_as_rfc_6960_says()
    {
        var handler = new Answering(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([9]) });
        using var client = new HttpClient(handler);

        var response = new HttpRevocationSource(client).FetchOcsp(Responder, [4, 5]);

        Assert.Equal([9], response);
        var request = Assert.Single(handler.Seen);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("application/ocsp-request", request.ContentType);
        Assert.Equal([4, 5], request.Body);
    }

    [Fact]
    public void An_http_error_is_a_request_exception()
    {
        using var client = new HttpClient(new Answering(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        Assert.Throws<HttpRequestException>(() => new HttpRevocationSource(client).FetchCrl(ListAt));
    }

    [Fact]
    public void A_responder_slower_than_the_timeout_is_a_request_exception_that_says_so()
    {
        using var client = new HttpClient(new Hanging());

        var error = Assert.Throws<HttpRequestException>(() => new HttpRevocationSource(client, TimeSpan.FromMilliseconds(200)).FetchOcsp(Responder, [1]));

        Assert.Contains("0.2 seconds", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_timeout_that_is_not_positive_is_refused()
        => Assert.Throws<ArgumentOutOfRangeException>(() => new HttpRevocationSource(timeout: TimeSpan.Zero));

    private sealed record Seen(HttpMethod Method, Uri? Uri, string? ContentType, byte[] Body);

    private sealed class Answering(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<Seen> Seen { get; } = [];

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Seen.Add(new Seen(request.Method, request.RequestUri, request.Content?.Headers.ContentType?.MediaType,
                request.Content is null ? [] : request.Content.ReadAsByteArrayAsync(cancellationToken).GetAwaiter().GetResult()));
            return answer(request);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(Send(request, cancellationToken));
    }

    /// <summary>A responder that never answers: it waits for the caller to give up, and is released when it does.</summary>
    private sealed class Hanging : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.WaitHandle.WaitOne();
            cancellationToken.ThrowIfCancellationRequested();
            throw new InvalidOperationException("The wait ended without a cancellation.");
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(Send(request, cancellationToken));
    }
}
