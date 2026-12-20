namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     Where an <see cref="EnableReportQueriesAttribute" /> boundary keeps its report queries (<c>__ReportQueries</c>), keyed in the container by
///     the boundary's type: EF Core's over the boundary's context, the Sql and documents engines' over its session.
/// </summary>
/// <remarks>The store reads and writes and decides nothing: what may be saved, published and run is <see cref="ReportQueries{TBoundary}" />'s.</remarks>
public interface IReportQueryStore
{
    /// <summary>The queries of <paramref name="tenantId" />.</summary>
    Task<IReadOnlyList<ReportQueryRecord>> ListAsync(string tenantId, CancellationToken ct = default);

    /// <summary>The query <paramref name="id" />, whatever its tenant; null when there is none.</summary>
    Task<ReportQueryRecord?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Adds <paramref name="record" />.</summary>
    Task InsertAsync(ReportQueryRecord record, CancellationToken ct = default);

    /// <summary>Writes <paramref name="record" />'s fields over the stored ones.</summary>
    Task UpdateAsync(ReportQueryRecord record, CancellationToken ct = default);

    /// <summary>Removes <paramref name="record" />.</summary>
    Task DeleteAsync(ReportQueryRecord record, CancellationToken ct = default);
}
