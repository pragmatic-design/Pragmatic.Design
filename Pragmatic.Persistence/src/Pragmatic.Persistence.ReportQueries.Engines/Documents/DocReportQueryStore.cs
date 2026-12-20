using Pragmatic.Persistence.Documents;

namespace Pragmatic.Persistence.ReportQueries.Engines.Documents;

/// <summary>
///     The <see cref="IReportQueryStore" /> of an <c>[EnableReportQueries]</c> boundary the documents engine serves: what EF Core's store does, on
///     the collection of the same name, through the boundary's session.
/// </summary>
public sealed class DocReportQueryStore(DocSession session) : IReportQueryStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportQueryRecord>> ListAsync(string tenantId, CancellationToken ct = default)
    {
        var documents = await session.Query<ReportQueryDocument>().Where((d, tenant) => d.TenantId == tenant, tenantId).ToListAsync(ct).ConfigureAwait(false);
        return documents.ConvertAll(ReportQueryFields.ToRecord);
    }

    /// <inheritdoc />
    public async Task<ReportQueryRecord?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var document = await session.Query<ReportQueryDocument>().FirstOrDefaultAsync((d, key) => d.Id == key, id, ct).ConfigureAwait(false);
        return document is null ? null : ReportQueryFields.ToRecord(document);
    }

    /// <inheritdoc />
    public Task InsertAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.InsertAsync(ReportQueryFields.From(new ReportQueryDocument(), record), ct);

    /// <inheritdoc />
    public Task UpdateAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.ReplaceAsync(ReportQueryFields.From(new ReportQueryDocument(), record), ct);

    /// <inheritdoc />
    public Task DeleteAsync(ReportQueryRecord record, CancellationToken ct = default)
        => session.DeleteAsync(ReportQueryFields.From(new ReportQueryDocument(), record), ct);
}
