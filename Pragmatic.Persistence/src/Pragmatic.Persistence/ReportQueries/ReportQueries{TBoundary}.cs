using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pragmatic.Identity;
using Pragmatic.MultiTenancy;
using Pragmatic.Result;
using Pragmatic.Result.Http;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The report queries of <typeparamref name="TBoundary" />, an <see cref="EnableReportQueriesAttribute" /> boundary: what the generated
///     routes call. A query belongs to a tenant, and a caller sees and changes those of theirs; which routes they may call is decided by the
///     routes' permissions (<c>{boundary}.reports.edit</c>, <c>.publish</c>, <c>.run</c>).
/// </summary>
/// <remarks>
///     <para>
///         A definition is checked when it is saved and again when it is published, against its entity's catalog and the caller's permissions:
///         a query naming a member that is not reportable, or one the caller may not read, is refused there, never at a run.
///     </para>
///     <para>
///         Scoped: the boundary's store and runner are (keyed by the boundary), and so is the caller.
///     </para>
/// </remarks>
public sealed partial class ReportQueries<TBoundary>(IServiceProvider services)
{
    private readonly IReportQueryStore _store = services.GetRequiredKeyedService<IReportQueryStore>(typeof(TBoundary));
    private readonly ICurrentUser? _caller = services.GetService<ICurrentUser>();
    private readonly ITenantContext? _tenant = services.GetService<ITenantContext>();
    private readonly TimeProvider _time = services.GetService<TimeProvider>() ?? TimeProvider.System;

    /// <summary>The queries of the caller's tenant, by name.</summary>
    public async Task<Result<IReadOnlyList<ReportQueryEntry>, IError>> ListAsync(CancellationToken ct = default)
    {
        if (SignedIn() is not { } caller)
            return Result<IReadOnlyList<ReportQueryEntry>, IError>.Failure(NotSignedIn());

        var records = await _store.ListAsync(caller.TenantId, ct).ConfigureAwait(false);
        return Result<IReadOnlyList<ReportQueryEntry>, IError>.Success(
            [.. records.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Id).Select(Entry)]);
    }

    /// <summary>The query <paramref name="id" />, when it is of the caller's tenant.</summary>
    public async Task<Result<ReportQueryEntry, IError>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var found = await FindAsync(id, ct).ConfigureAwait(false);
        return found.IsSuccess ? Result<ReportQueryEntry, IError>.Success(Entry(found.Value)) : Result<ReportQueryEntry, IError>.Failure(found.Error);
    }

    /// <summary>Deletes the query <paramref name="id" />, draft and publication.</summary>
    public async Task<VoidResult<IError>> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var found = await FindAsync(id, ct).ConfigureAwait(false);
        if (!found.IsSuccess)
            return VoidResult<IError>.Failure(found.Error);
        await _store.DeleteAsync(found.Value, ct).ConfigureAwait(false);
        return VoidResult<IError>.Success();
    }

    /// <summary>The query, when the caller is signed in and it is of their tenant.</summary>
    private async Task<Result<ReportQueryRecord, IError>> FindAsync(Guid id, CancellationToken ct)
    {
        if (SignedIn() is not { } caller)
            return Result<ReportQueryRecord, IError>.Failure(NotSignedIn());
        var record = await _store.FindAsync(id, ct).ConfigureAwait(false);
        return record is not null && record.TenantId == caller.TenantId
            ? Result<ReportQueryRecord, IError>.Success(record)
            : Result<ReportQueryRecord, IError>.Failure(NotFound(id));
    }

    private static ReportQueryEntry Entry(ReportQueryRecord record) => new()
    {
        Id = record.Id,
        Name = record.Name,
        Source = record.Source,
        Draft = Parse(record.Draft),
        Published = record.IsPublished ? Parse(record.Published) : null,
        Columns = record.IsPublished ? ColumnsOf(record) : [],
        PublishedAt = record.IsPublished ? record.PublishedAt : null,
        UpdatedAt = record.UpdatedAt,
    };

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static List<ReportColumn> ColumnsOf(ReportQueryRecord record)
        => JsonSerializer.Deserialize(record.PublishedColumns, ReportQueriesJsonContext.Default.ListReportColumn) ?? [];

    /// <summary>The caller, or null when nobody is signed in.</summary>
    /// <remarks>
    ///     The tenant is the request's, as the rows' filter reads it (<see cref="ITenantContext" />), then the user's claim: a query and the rows it
    ///     reads belong to the same tenant, whichever way the host resolves it.
    /// </remarks>
    private Caller? SignedIn()
        => _caller is { IsAuthenticated: true, Id.Length: > 0 } user
            ? new Caller(user.Id, (_tenant is { IsResolved: true, TenantId: { } resolved } ? resolved : user.TenantId) ?? "")
            : null;

    private static UnauthorizedError NotSignedIn() => new() { Reason = "MissingToken" };

    private static NotFoundError NotFound(object id) => NotFoundError.For("ReportQuery", id.ToString());

    private sealed record Caller(string Id, string TenantId);
}
