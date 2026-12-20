using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.ReportQueries;

namespace Pragmatic.Persistence.EFCore.ReportQueries;

/// <summary>The <see cref="IReportQueryStore" /> of an <see cref="EnableReportQueriesAttribute" /> boundary EF Core persists: over its context.</summary>
/// <remarks>Each write saves at once: a query is not part of a unit of work the caller is building.</remarks>
public sealed class EfReportQueryStore(DbContext context) : IReportQueryStore
{
    private DbSet<ReportQueryRecord> Records => context.Set<ReportQueryRecord>();

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportQueryRecord>> ListAsync(string tenantId, CancellationToken ct = default)
        => await Records.AsNoTracking().Where(r => r.TenantId == tenantId).ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<ReportQueryRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Records.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    /// <inheritdoc />
    public async Task InsertAsync(ReportQueryRecord record, CancellationToken ct = default)
    {
        Records.Add(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(ReportQueryRecord record, CancellationToken ct = default)
    {
        Records.Update(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(ReportQueryRecord record, CancellationToken ct = default)
    {
        Records.Remove(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <summary>Saves, then lets the record go: the next read of it is the database's, as the reads here are untracked.</summary>
    private async Task SaveAsync(ReportQueryRecord record, CancellationToken ct)
    {
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        context.Entry(record).State = EntityState.Detached;
    }
}
