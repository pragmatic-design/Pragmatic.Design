using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Internationalization.Providers;
using Pragmatic.MultiTenancy;
using Pragmatic.Pipeline;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     Runs an import a row at a time (#1142): each row in a scope of its own, so a row refused after its write was applied leaves nothing a
///     later row's save could write, and each row saved, or judged, by itself.
/// </summary>
/// <remarks>
///     The tenant the import runs for is carried into every row's scope as the ambient one (<see cref="TenantScope" />), which a fresh scope's
///     tenant context falls back to; the caller travels with the request, whose user every scope reads.
/// </remarks>
public static class ImportRunner
{
    /// <summary>
    ///     Writes, or under <paramref name="dryRun" /> judges, every row of <paramref name="table" /> through <paramref name="row" />, reporting
    ///     progress every <paramref name="batchSize" /> rows.
    /// </summary>
    public static async Task<ImportReport> RunAsync(
        ImportTable table,
        IReadOnlyList<string> columns,
        IStringLocalizer? localizer,
        string entity,
        bool dryRun,
        IServiceProvider services,
        ImportRow row,
        int batchSize,
        Func<int, CancellationToken, Task>? progress,
        bool internalCalls,
        CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(table);
        Ensure.Ensure.ThrowIfNull(services);
        Ensure.Ensure.ThrowIfNull(row);
        var positions = new ImportColumns(table, columns, localizer, entity);
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        using var tenant = CarryTenant(services);

        var results = new List<ImportRowResult>(table.Rows.Count);
        for (var i = 0; i < table.Rows.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                // A job has no caller to check: its rows run as the internal calls the import that scheduled it was permitted to make.
                using var call = internalCalls ? scope.ServiceProvider.GetService<ICallContext>()?.EnterInternalCall() : null;
                results.Add(await row(table.Rows[i], i + 1, positions, scope.ServiceProvider, dryRun, ct).ConfigureAwait(false));
            }

            if (progress is not null && ((i + 1) % Math.Max(1, batchSize) == 0 || i + 1 == table.Rows.Count))
                await progress(i + 1, ct).ConfigureAwait(false);
        }

        return new ImportReport(dryRun, positions.Unknown, results);
    }

    /// <summary>The request's tenant as the ambient one, for the rows' scopes; nothing when no tenant is resolved.</summary>
    private static IDisposable? CarryTenant(IServiceProvider services)
        => services.GetService<ITenantContext>() is { IsResolved: true, TenantId: { } id } tenant ? TenantScope.BeginScope(id, tenant.TenantName) : null;
}
