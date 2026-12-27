using System.Net.Http.Headers;
using System.Text;

namespace Pragmatic.Pdf;

/// <summary>A time-stamping authority reached over HTTP (RFC 3161 §3.4), with basic authentication when it asks for it.</summary>
/// <param name="url">Where the authority takes requests.</param>
/// <param name="userName">The user name for basic authentication; null for none.</param>
/// <param name="password">The password for basic authentication.</param>
public sealed class HttpTimestampAuthority(Uri url, string? userName = null, string? password = null) : IPdfTimestampAuthority
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>Where the authority takes requests.</summary>
    public Uri Url { get; } = url ?? throw new ArgumentNullException(nameof(url));

    /// <inheritdoc />
    /// <remarks>The call blocks until the authority answers, at most 30 seconds.</remarks>
    public byte[] RequestTimestamp(byte[] request)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var message = new HttpRequestMessage(HttpMethod.Post, Url) { Content = new ByteArrayContent(request) };
        message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/timestamp-query");
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/timestamp-reply"));
        if (userName is not null)
            message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(userName + ":" + password)));
        try
        {
            using var response = Client.Send(message);
            response.EnsureSuccessStatusCode();
            using var stream = response.Content.ReadAsStream();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (TaskCanceledException e)
        {
            // The client's timeout surfaces as a cancellation nobody asked for.
            throw new HttpRequestException($"The time-stamping authority at {Url} did not answer within {Client.Timeout.TotalSeconds:0} seconds.", e);
        }
    }
}
