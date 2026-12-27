using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Pragmatic.Pdf.Tests.Signing;

/// <summary>
///     A one-request HTTP server on the loopback address, written on a socket so it needs no URL reservation on any platform:
///     it reads one POST, hands the body to an authority, and answers with what it returns and the status given.
/// </summary>
internal sealed class LoopbackAuthorityServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Task _serving;

    public LoopbackAuthorityServer(IPdfTimestampAuthority authority, int status = 200)
    {
        _listener.Start();
        Url = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/tsa");
        _serving = Task.Run(() => Serve(authority, status));
    }

    public Uri Url { get; }

    public string? ContentType { get; private set; }

    public string? Authorization { get; private set; }

    private async Task Serve(IPdfTimestampAuthority authority, int status)
    {
        using var client = await _listener.AcceptTcpClientAsync();
        using var stream = client.GetStream();
        var head = new List<byte>();
        while (head.Count < 4 || !(head[^4] == '\r' && head[^3] == '\n' && head[^2] == '\r' && head[^1] == '\n'))
        {
            var b = stream.ReadByte();
            if (b < 0)
                return;
            head.Add((byte)b);
        }

        var lines = Encoding.ASCII.GetString([.. head]).Split("\r\n");
        var length = 0;
        foreach (var line in lines)
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
                continue;
            var name = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();
            if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                length = int.Parse(value, CultureInfo.InvariantCulture);
            else if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
                ContentType = value;
            else if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase))
                Authorization = value;
        }

        var body = new byte[length];
        await stream.ReadExactlyAsync(body);
        var answer = status == 200 ? authority.RequestTimestamp(body) : [];
        var header = Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Error")}\r\nContent-Type: application/timestamp-reply\r\nContent-Length: {answer.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(header);
        await stream.WriteAsync(answer);
    }

    public void Dispose()
    {
        _listener.Stop();
        try
        {
            _serving.Wait(TimeSpan.FromSeconds(5));
        }
        catch (AggregateException e) when (e.InnerException is SocketException or ObjectDisposedException or IOException)
        {
            // The listener stopped under an accept that never came: the test had no request to make.
        }
    }
}
