using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Configuration;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.ReportQueries;

public sealed partial class ReportQueries<TBoundary>
{
    /// <summary>
    ///     Runs the published query <paramref name="id" /> for the caller, inside the tenant's limits: the rows of their tenant they may see, in
    ///     the columns fixed at publication.
    /// </summary>
    public async Task<Result<ReportQueryResult, IError>> RunAsync(Guid id, CancellationToken ct = default)
    {
        var found = await FindAsync(id, ct).ConfigureAwait(false);
        if (!found.IsSuccess)
            return Result<ReportQueryResult, IError>.Failure(found.Error);
        var record = found.Value;
        if (!record.IsPublished)
            return Result<ReportQueryResult, IError>.Failure(new ConflictError { EntityType = "ReportQuery", EntityId = id.ToString(), Reason = "The query was never published: publish its draft before running it." });

        var definition = JsonSerializer.Deserialize(record.Published, ReportQueriesJsonContext.Default.ReportQueryDefinition)!;
        var planned = PlanOf(definition);
        if (!planned.IsSuccess)
            return Result<ReportQueryResult, IError>.Failure(planned.Error);
        var plan = planned.Value;
        var columns = ColumnsOf(record);
        if (!columns.SequenceEqual(plan.Columns))
            return Result<ReportQueryResult, IError>.Failure(new ConflictError
            {
                EntityType = "ReportQuery",
                EntityId = id.ToString(),
                Reason = "The published query no longer answers the columns it was published with (its entity's catalog changed): publish it again.",
            });

        var limits = await LimitsAsync(SignedIn()!.TenantId, ct).ConfigureAwait(false);
        // The query's own limit cuts its rows; the tenant's refuses a run that would exceed it, rather than answer a cut that reads as complete.
        var ownLimit = plan.Limit is { } own && own <= limits.MaxRows;
        var wanted = ownLimit ? plan.Limit!.Value : limits.MaxRows;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limits.Timeout);
        IReadOnlyList<Expressions.ReportRow> rows;
        try
        {
            var runner = services.GetRequiredKeyedService<IReportRunner>(typeof(TBoundary));
            rows = await plan.Source.RunAsync(runner, plan, wanted + 1, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Result<ReportQueryResult, IError>.Failure(BusinessRuleError.Create(
                "report-query-timeout", $"The query ran longer than the limit of {limits.Timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds (ReportQueries:TimeoutSeconds)."));
        }

        if (rows.Count > wanted)
        {
            if (!ownLimit)
                return Result<ReportQueryResult, IError>.Failure(BusinessRuleError.Create(
                    "report-query-max-rows", $"The query answers more than the limit of {limits.MaxRows.ToString(CultureInfo.InvariantCulture)} rows (ReportQueries:MaxRows): filter it, group it more coarsely, or give it a lower limit."));
            rows = [.. rows.Take(wanted)];
        }

        var values = plan.Present(rows);
        return Result<ReportQueryResult, IError>.Success(new ReportQueryResult
        {
            Columns = columns,
            Rows = JsonSerializer.SerializeToElement([.. values], ReportQueriesJsonContext.Default.ListObjectArray),
        });
    }

    /// <summary>The tenant's limits: its overrides in the configuration store, then the application's, then the defaults.</summary>
    private async Task<ReportQueryLimits> LimitsAsync(string tenantId, CancellationToken ct)
    {
        var defaults = services.GetService<ReportQueryLimits>() ?? new ReportQueryLimits();
        if (services.GetService<IConfigurationStore>() is not { } store)
            return defaults;
        var timeout = await ReadAsync(store, ReportQueryLimits.TimeoutKey, tenantId, ct).ConfigureAwait(false);
        var maxRows = await ReadAsync(store, ReportQueryLimits.MaxRowsKey, tenantId, ct).ConfigureAwait(false);
        return new ReportQueryLimits
        {
            Timeout = timeout is > 0 ? TimeSpan.FromSeconds(timeout.Value) : defaults.Timeout,
            MaxRows = maxRows is > 0 ? maxRows.Value : defaults.MaxRows,
        };
    }

    private static async Task<int?> ReadAsync(IConfigurationStore store, string key, string tenantId, CancellationToken ct)
    {
        var text = tenantId.Length > 0 ? await store.GetAsync(key, tenantId, ct).ConfigureAwait(false) : null;
        text ??= await store.GetAsync(key, ct).ConfigureAwait(false);
        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }
}
