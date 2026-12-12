using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Pragmatic.Composition.Hosting;

/// <summary>
///     Whether a host that failed to start falls back to the maintenance page, or lets the failure end the process.
/// </summary>
/// <remarks>
///     The generated entry asks this once, after <c>builder.Build()</c> and before anything that can fail.
/// </remarks>
public static class MaintenanceOnStartupFailure
{
    /// <summary>The configuration key that switches the fallback off.</summary>
    public const string ConfigurationKey = "Pragmatic:MaintenanceMode:EnableOnStartupFailure";

    // ASP.NET's in-memory server, the one WebApplicationFactory substitutes for Kestrel. Named rather than
    // referenced: the host must not depend on the test package to recognise it.
    private const string TestServerTypeName = "Microsoft.AspNetCore.TestHost.TestServer";

    /// <summary>Whether <paramref name="app" /> enters maintenance mode when its start fails.</summary>
    /// <param name="app">The built application, before it starts.</param>
    /// <param name="options">The host's maintenance options.</param>
    /// <returns>
    ///     False when <see cref="MaintenanceModeOptions.EnableOnStartupFailure" /> is off, when
    ///     <see cref="ConfigurationKey" /> is <c>false</c>, or when the host runs under a test server.
    /// </returns>
    /// <remarks>
    ///     Under a test server the fallback can only do harm. The page is a second application on a real socket,
    ///     which the test cannot reach, while <c>WebApplicationFactory</c> waits for the first one to start: a
    ///     test that should fail hangs instead. So the host decides this, rather than every test factory.
    /// </remarks>
    public static bool AppliesTo(WebApplication app, MaintenanceModeOptions options)
    {
        Ensure.Ensure.ThrowIfNull(app);
        Ensure.Ensure.ThrowIfNull(options);

        if (!options.EnableOnStartupFailure
            || string.Equals(app.Configuration[ConfigurationKey], "false", StringComparison.OrdinalIgnoreCase))
            return false;

        return app.Services.GetService<IServer>()?.GetType().FullName != TestServerTypeName;
    }
}
