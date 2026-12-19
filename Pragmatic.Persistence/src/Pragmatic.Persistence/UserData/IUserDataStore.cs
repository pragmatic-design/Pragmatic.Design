namespace Pragmatic.Persistence.UserData;

/// <summary>
///     Where an <see cref="EnableUserDataAttribute" /> boundary keeps its users' documents (<c>__UserData</c>), keyed in the container by the
///     boundary's type: EF Core's over the boundary's context, the Sql and documents engines' over its session.
/// </summary>
/// <remarks>
///     The store reads and writes and decides nothing: who may see and change a document is <see cref="UserData{TBoundary}" />'s.
/// </remarks>
public interface IUserDataStore
{
    /// <summary>
    ///     The documents of <paramref name="kind" /> for <paramref name="target" /> in <paramref name="tenantId" /> that are
    ///     <paramref name="ownerId" />'s or shared with anyone.
    /// </summary>
    Task<IReadOnlyList<UserDataRecord>> ListAsync(string tenantId, string kind, string target, string ownerId, CancellationToken ct = default);

    /// <summary>The document <paramref name="id" />, whoever's it is; null when there is none.</summary>
    Task<UserDataRecord?> FindAsync(Guid id, CancellationToken ct = default);

    /// <summary>Adds <paramref name="record" />.</summary>
    Task InsertAsync(UserDataRecord record, CancellationToken ct = default);

    /// <summary>Writes <paramref name="record" />'s fields over the stored ones.</summary>
    Task UpdateAsync(UserDataRecord record, CancellationToken ct = default);

    /// <summary>Removes <paramref name="record" />.</summary>
    Task DeleteAsync(UserDataRecord record, CancellationToken ct = default);
}
