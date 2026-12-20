using Pragmatic.Persistence.Sql;

namespace Pragmatic.Persistence.ReportQueries.Engines.Sql;

/// <summary>
///     The <see cref="IReportQueryStore" /> of an <c>[EnableReportQueries]</c> boundary the Sql engine serves: what EF Core's store does, on the
///     same table, through the boundary's session.
/// </summary>
public sealed class SqlReportQueryStore(SqlSession session) : IReportQueryStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportQueryRecord>> ListAsync(string tenantId, CancellationToken ct = default)
    {
        var rows = await session.Query<ReportQueryRow>().Where((r, tenant) => r.TenantId == tenant, tenantId).ToListAsync(ct).ConfigureAwait(false);
        return rows.ConvertAll(ReportQueryFields.ToRecord);
    }

    /// <inheritdoc />
    public async Task<ReportQueryRecord?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var row = await session.Query<ReportQueryRow>().FirstOrDefaultAsync((r, key) => r.Id == key, id, ct).ConfigureAwait(false);
        return row is null ? null : ReportQueryFields.ToRecord(row);
    }

    /// <inheritdoc />
    public Task InsertAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.InsertAsync(ReportQueryFields.From(new ReportQueryRow(), record), ct);

    /// <inheritdoc />
    public Task UpdateAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.UpdateAsync(ReportQueryFields.From(new ReportQueryRow(), record), ct);

    /// <inheritdoc />
    public Task DeleteAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.DeleteAsync(ReportQueryFields.From(new ReportQueryRow(), record), ct);
}
