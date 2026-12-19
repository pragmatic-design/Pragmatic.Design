using Microsoft.EntityFrameworkCore;
using Pragmatic.Persistence.UserData;

namespace Pragmatic.Persistence.EFCore.UserData;

/// <summary>The <see cref="IUserDataStore" /> of an <see cref="EnableUserDataAttribute" /> boundary EF Core persists: over its context.</summary>
/// <remarks>Each write saves at once: a document is not part of a unit of work the caller is building.</remarks>
public sealed class EfUserDataStore(DbContext context) : IUserDataStore
{
    private DbSet<UserDataRecord> Records => context.Set<UserDataRecord>();

    /// <inheritdoc />
    public async Task<IReadOnlyList<UserDataRecord>> ListAsync(string tenantId, string kind, string target, string ownerId, CancellationToken ct = default)
        => await Records.AsNoTracking()
            .Where(r => r.TenantId == tenantId && r.Kind == kind && r.Target == target
                        && (r.OwnerId == ownerId || r.SharedWithRole != "" || r.SharedWithTenant))
            .ToListAsync(ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<UserDataRecord?> FindAsync(Guid id, CancellationToken ct = default)
        => Records.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);

    /// <inheritdoc />
    public async Task InsertAsync(UserDataRecord record, CancellationToken ct = default)
    {
        Records.Add(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task UpdateAsync(UserDataRecord record, CancellationToken ct = default)
    {
        Records.Update(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task DeleteAsync(UserDataRecord record, CancellationToken ct = default)
    {
        Records.Remove(record);
        await SaveAsync(record, ct).ConfigureAwait(false);
    }

    /// <summary>Saves, then lets the record go: the next read of it is the database's, as the reads here are untracked.</summary>
    private async Task SaveAsync(UserDataRecord record, CancellationToken ct)
    {
        await context.SaveChangesAsync(ct).ConfigureAwait(false);
        context.Entry(record).State = EntityState.Detached;
    }
}
