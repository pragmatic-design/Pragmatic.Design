using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Pragmatic.Composition.ControlPlane;
using Pragmatic.ControlPlane;

namespace Pragmatic.Composition.Hosting;

/// <summary>
///     Writes the aggregated health as JSON: the overall status, then each contributor's status and message by name.
/// </summary>
/// <remarks>
///     <para>
///         The default writer wrote the overall status alone, so an operator reading <c>Unhealthy</c> could not tell which
///         database or transport was down without the logs.
///     </para>
///     <para>
///         Only names, statuses and the contributors' messages: a contributor's data stays out, since the endpoint is read by
///         whoever can reach it. Written with a <see cref="Utf8JsonWriter" />, no serializer contract to keep AOT-safe.
///     </para>
/// </remarks>
public static class HostHealthResponseWriter
{
    /// <summary>Writes <paramref name="report" /> to the response as <c>application/json</c>.</summary>
    public static async Task WriteAsync(HttpContext context, HealthReport report)
    {
        Ensure.Ensure.ThrowIfNull(context);
        Ensure.Ensure.ThrowIfNull(report);

        context.Response.ContentType = "application/json; charset=utf-8";

        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("status", report.Status.ToString());

            json.WriteStartObject("contributors");
            foreach (var entry in report.Entries.Values)
            {
                if (entry.Data.TryGetValue(ControlPlaneHealthCheck.ContributorsKey, out var value)
                    && value is IReadOnlyDictionary<string, ContributorHealthReport> contributors)
                {
                    foreach (var (name, contributor) in contributors.OrderBy(c => c.Key, StringComparer.Ordinal))
                    {
                        json.WriteStartObject(name);
                        json.WriteString("status", contributor.Status.ToString());
                        if (contributor.Message is not null)
                            json.WriteString("message", contributor.Message);
                        json.WriteEndObject();
                    }
                }
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        await context.Response.Body.WriteAsync(buffer.GetBuffer().AsMemory(0, (int)buffer.Length), context.RequestAborted).ConfigureAwait(false);
    }
}
