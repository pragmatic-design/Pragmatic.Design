using Pragmatic.Persistence.Sql;

namespace Pragmatic.Persistence.UserData.Engines.Sql;

/// <summary>
///     The <see cref="IUserDataStore" /> of an <c>[EnableUserData]</c> boundary the Sql engine serves: what EF Core's store does, on the same
///     table, through the boundary's session.
/// </summary>
public sealed class SqlUserDataStore(SqlSession session) : IUserDataStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserDataRecord>> ListAsync(string tenantId, string kind, string target, string ownerId, CancellationToken ct = default)
    {
        var rows = await session.Query<UserDataRow>()
            .Where((r, a) => r.TenantId == a.Tenant && r.Kind == a.Kind && r.Target == a.Target
                             && (r.OwnerId == a.Owner || r.SharedWithRole != "" || r.SharedWithTenant),
                (Tenant: tenantId, Kind: kind, Target: target, Owner: ownerId))
            .ToListAsync(ct).ConfigureAwait(false);
        return rows.ConvertAll(UserDataFields.ToRecord);
    }

    /// <inheritdoc />
    public async Task<UserDataRecord?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var row = await session.Query<UserDataRow>().FirstOrDefaultAsync((r, key) => r.Id == key, id, ct).ConfigureAwait(false);
        return row is null ? null : UserDataFields.ToRecord(row);
    }

    /// <inheritdoc />
    public Task InsertAsync(UserDataRecord record, CancellationToken ct = default)
        => session.InsertAsync(UserDataFields.From(new UserDataRow(), record), ct);

    /// <inheritdoc />
    public Task UpdateAsync(UserDataRecord record, CancellationToken ct = default)
        => session.UpdateAsync(UserDataFields.From(new UserDataRow(), record), ct);

    /// <inheritdoc />
    public Task DeleteAsync(UserDataRecord record, CancellationToken ct = default)
        => session.DeleteAsync(UserDataFields.From(new UserDataRow(), record), ct);
}
