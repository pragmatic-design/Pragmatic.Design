using Pragmatic.Persistence.Documents;

namespace Pragmatic.Persistence.UserData.Engines.Documents;

/// <summary>
///     The <see cref="IUserDataStore" /> of an <c>[EnableUserData]</c> boundary the documents engine serves: what EF Core's store does, on the
///     collection of the same name, through the boundary's session.
/// </summary>
public sealed class DocUserDataStore(DocSession session) : IUserDataStore
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<UserDataRecord>> ListAsync(string tenantId, string kind, string target, string ownerId, CancellationToken ct = default)
    {
        var documents = await session.Query<UserDataDocument>()
            .Where((d, a) => d.TenantId == a.Tenant && d.Kind == a.Kind && d.Target == a.Target
                             && (d.OwnerId == a.Owner || d.SharedWithRole != "" || d.SharedWithTenant),
                (Tenant: tenantId, Kind: kind, Target: target, Owner: ownerId))
            .ToListAsync(ct).ConfigureAwait(false);
        return documents.ConvertAll(UserDataFields.ToRecord);
    }

    /// <inheritdoc />
    public async Task<UserDataRecord?> FindAsync(Guid id, CancellationToken ct = default)
    {
        var document = await session.Query<UserDataDocument>().FirstOrDefaultAsync((d, key) => d.Id == key, id, ct).ConfigureAwait(false);
        return document is null ? null : UserDataFields.ToRecord(document);
    }

    /// <inheritdoc />
    public Task InsertAsync(UserDataRecord record, CancellationToken ct = default)
        => session.InsertAsync(UserDataFields.From(new UserDataDocument(), record), ct);

    /// <inheritdoc />
    public Task UpdateAsync(UserDataRecord record, CancellationToken ct = default)
        => session.ReplaceAsync(UserDataFields.From(new UserDataDocument(), record), ct);

    /// <inheritdoc />
    public Task DeleteAsync(UserDataRecord record, CancellationToken ct = default)
        => session.DeleteAsync(UserDataFields.From(new UserDataDocument(), record), ct);
}
