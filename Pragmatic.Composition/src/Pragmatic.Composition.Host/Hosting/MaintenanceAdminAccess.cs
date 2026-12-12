using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;

namespace Pragmatic.Composition.Hosting;

/// <summary>
///     Who may use the maintenance admin surface: the restart verb and the panel of the startup-failure page, and
///     every admin endpoint of a running host.
/// </summary>
/// <remarks>
///     <para>
///         With <see cref="MaintenanceModeOptions.AdminApiKey" /> set, the key is the only credential, wherever the
///         request comes from. Without it, a caller on loopback is allowed <b>in Development only</b>: behind a
///         reverse proxy on the same machine every request arrives from loopback, so outside Development loopback
///         would authorise whoever reached the proxy — and a restart stops the process.
///     </para>
///     <para>
///         A connection with no remote address authorises nothing, in any environment. It is not proof of being
///         in-process; it is only the absence of an address.
///     </para>
/// </remarks>
internal static class MaintenanceAdminAccess
{
    /// <summary>The header that carries the API key.</summary>
    public const string KeyHeader = "X-Maintenance-Key";

    /// <summary>Whether a key is configured and the request carries a different one (or none).</summary>
    public static bool HasWrongKey(HttpContext context, MaintenanceModeOptions options)
        => options.AdminApiKey is { } expected && !KeyMatches(context.Request.Headers[KeyHeader].ToString(), expected);

    /// <summary>Whether the request may use the admin surface.</summary>
    public static bool Allows(HttpContext context, MaintenanceModeOptions options, bool isDevelopment)
    {
        if (options.AdminApiKey is { } expected)
            return KeyMatches(context.Request.Headers[KeyHeader].ToString(), expected);

        return isDevelopment && IsLoopback(context.Connection.RemoteIpAddress);
    }

    private static bool IsLoopback(IPAddress? remote)
        => remote is not null
           && (IPAddress.IsLoopback(remote) || (remote.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(remote.MapToIPv4())));

    /// <summary>
    ///     Constant-time comparison. Both inputs are SHA-256 hashed first so the comparison takes the same time
    ///     whatever their lengths: a raw <c>CryptographicOperations.FixedTimeEquals</c> returns early on
    ///     differing lengths and so leaks the key's length.
    /// </summary>
    private static bool KeyMatches(string provided, string expected)
    {
        Span<byte> providedHash = stackalloc byte[32];
        Span<byte> expectedHash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(provided), providedHash);
        SHA256.HashData(Encoding.UTF8.GetBytes(expected), expectedHash);
        return CryptographicOperations.FixedTimeEquals(providedHash, expectedHash);
    }
}
