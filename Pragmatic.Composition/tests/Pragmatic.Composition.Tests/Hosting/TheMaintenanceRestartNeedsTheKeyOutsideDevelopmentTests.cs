using System.Net;
using Pragmatic.Composition.Hosting;
using Pragmatic.Testing.Assertions;
using Xunit;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     Outside Development the restart verb and the panel answer only to the API key.
/// </summary>
/// <remarks>
///     Loopback is not an identity: behind a reverse proxy on the same machine every request arrives from it, so
///     authorising loopback authorised whoever reached the proxy, and a restart stops the process. A connection
///     with no remote address is no better a credential. Both surfaces are covered: the page a host serves after
///     a failed start, and the admin endpoints a running host maps.
/// </remarks>
public sealed class TheMaintenanceRestartNeedsTheKeyOutsideDevelopmentTests
{
    private const string Key = "the-operators-key";

    private static readonly Exception Failure = new InvalidOperationException("boom");

    public static TheoryData<string, string, string?> RefusedCallers => new()
    {
        // surface, path, remote address (null: none)
        { "page", "/admin/maintenance/restart", "127.0.0.1" },
        { "page", "/admin/maintenance/restart", "::1" },
        { "page", "/admin/maintenance/restart", null },
        { "page", "/admin/maintenance/panel", "127.0.0.1" },
        { "admin", "/admin/maintenance/restart", "127.0.0.1" },
        { "admin", "/admin/maintenance/restart", null },
        { "admin", "/admin/maintenance/panel", "127.0.0.1" },
    };

    [Theory]
    [MemberData(nameof(RefusedCallers))]
    public async Task InProduction_WithoutAKeyConfigured_NoCallerIsAllowed(string surface, string path, string? from)
    {
        var (status, _) = await Send(surface, new MaintenanceModeOptions(), isDevelopment: false, path, Address(from));

        status.Should().Be(403);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("admin")]
    public async Task InProduction_TheRightKey_IsAllowed(string surface)
    {
        var (status, _) = await Send(surface, new MaintenanceModeOptions { AdminApiKey = Key }, isDevelopment: false,
            "/admin/maintenance/restart", IPAddress.Parse("203.0.113.7"), Key);

        status.Should().Be(200);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("admin")]
    public async Task InProduction_AWrongKeyFromLoopback_IsRefused(string surface)
    {
        var (status, _) = await Send(surface, new MaintenanceModeOptions { AdminApiKey = Key }, isDevelopment: false,
            "/admin/maintenance/restart", IPAddress.Loopback, "the-operators-kez");

        status.Should().BeOneOf(401, 403);
    }

    /// <summary>Development keeps what a developer has now: loopback alone restarts.</summary>
    [Theory]
    [InlineData("page")]
    [InlineData("admin")]
    public async Task InDevelopment_LoopbackWithoutAKey_IsAllowed(string surface)
    {
        var (status, _) = await Send(surface, new MaintenanceModeOptions(), isDevelopment: true,
            "/admin/maintenance/restart", IPAddress.Loopback);

        status.Should().Be(200);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("admin")]
    public async Task InDevelopment_NoRemoteAddress_IsRefused(string surface)
    {
        var (status, _) = await Send(surface, new MaintenanceModeOptions(), isDevelopment: true,
            "/admin/maintenance/restart", null);

        status.Should().Be(403);
    }

    private static Task<(int Status, string Body)> Send(
        string surface, MaintenanceModeOptions options, bool isDevelopment, string path, IPAddress? from, string? key = null)
    {
        var method = path.EndsWith("/restart", StringComparison.Ordinal) ? "POST" : "GET";
        return surface == "page"
            ? MaintenanceRequest.ToTheStartupFailurePage(Failure, options, isDevelopment, method, path, from, key)
            : MaintenanceRequest.ToTheAdminEndpoints(options, isDevelopment, method, path, from, key);
    }

    private static IPAddress? Address(string? from) => from is null ? null : IPAddress.Parse(from);
}
