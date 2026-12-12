using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pragmatic.Composition.Hosting;

namespace Pragmatic.Composition.Tests.Hosting;

/// <summary>
///     One request through a maintenance surface, from an address the test chooses.
/// </summary>
/// <remarks>
///     The pipeline is the application's own, built without a server: a real connection always comes from
///     somewhere, and two of the cases under test are a caller on loopback and a caller with no address at all.
/// </remarks>
internal static class MaintenanceRequest
{
    /// <summary>The page a host serves after it failed to start.</summary>
    public static Task<(int Status, string Body)> ToTheStartupFailurePage(
        Exception failure, MaintenanceModeOptions options, bool isDevelopment,
        string method, string path, IPAddress? from, string? key = null)
        => SendAsync(isDevelopment, app => new MaintenanceMode(failure, options, isDevelopment).Configure(app), method, path, from, key);

    /// <summary>The admin endpoints a running host maps under <see cref="MaintenanceModeOptions.AdminPath" />.</summary>
    public static Task<(int Status, string Body)> ToTheAdminEndpoints(
        MaintenanceModeOptions options, bool isDevelopment, string method, string path, IPAddress? from, string? key = null)
        => SendAsync(isDevelopment, app =>
        {
            app.UseRouting();
            MaintenanceAdminEndpoints.Map(app, options);
            app.UseEndpoints(_ => { });
        }, method, path, from, key);

    private static async Task<(int Status, string Body)> SendAsync(
        bool isDevelopment, Action<WebApplication> configure, string method, string path, IPAddress? from, string? key)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = isDevelopment ? Environments.Development : Environments.Production,
        });
        builder.Logging.ClearProviders();
        var app = builder.Build();
        try
        {
            configure(app);
            var pipeline = ((IApplicationBuilder)app).Build();

            var context = new DefaultHttpContext { RequestServices = app.Services };
            context.Request.Method = method;
            context.Request.Path = path;
            context.Connection.RemoteIpAddress = from;
            if (key is not null)
                context.Request.Headers["X-Maintenance-Key"] = key;
            context.Response.Body = new MemoryStream();

            await pipeline(context).ConfigureAwait(false);

            context.Response.Body.Position = 0;
            using var reader = new StreamReader(context.Response.Body);
            return (context.Response.StatusCode, await reader.ReadToEndAsync().ConfigureAwait(false));
        }
        finally
        {
            await app.DisposeAsync().ConfigureAwait(false);
        }
    }
}
