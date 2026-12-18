using Pragmatic.Persistence.Associations;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     <c>[Associates&lt;TParent, TChild&gt;]</c> on the Sql engine (<see cref="AssociationWriteJudge" />): what EF Core's <c>AssociationInterceptor</c>
///     does, on the unit of work's entries.
/// </summary>
/// <remarks>
///     A side is the tracked row when the unit of work holds it, else a read through its repository (<see cref="SqlRecordReaders" />); the links are
///     read through the association's repository (<see cref="SqlSpecificationReaders" />). Both under the caller's filters. A link a delete cascades
///     to is removed here, as the caller's own removal would be, and the soft delete rules then see it.
/// </remarks>
public sealed partial class SqlUnitOfWork
{
    private async Task JudgeAssociationsAsync(CancellationToken ct)
    {
        if (!AssociationRules.Any)
            return;

        // A snapshot: a read tracks what it returns, and the entries cannot change under an enumeration.
        var writes = _entries.Where(e => e.State != SqlEntryState.Unchanged).Select(Describe).ToList();
        if (writes.Count == 0)
            return;

        var cascaded = await new AssociationWriteJudge(new SqlAssociationStore(this)).JudgeAsync(writes, ct).ConfigureAwait(false);
        var dialect = Session.Dialect;
        foreach (var link in cascaded)
        {
            // Read through the repository, so tracked: a soft-deleted one changes its flags, which makes it modified as the save's detection would.
            Remove(link, static _ => Task.FromResult(true));
            if (EntryOf(link) is { State: SqlEntryState.Unchanged } entry && entry.ChangedColumns(dialect) != 0)
                entry.State = SqlEntryState.Modified;
        }
    }

    private static AssociationWrite Describe(SqlEntry entry) => entry.State switch
    {
        SqlEntryState.Added => new AssociationWrite(entry.Entity, AssociationWriteKind.Added),
        SqlEntryState.Deleted => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        _ when entry.IsSoftDeleting => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        _ => new AssociationWrite(entry.Entity, AssociationWriteKind.Modified),
    };

    /// <summary>The record of a side: the tracked row when there is one (none when the save deletes it), else a read under the caller's filters.</summary>
    internal async ValueTask<object?> AssociationSideAsync(Type type, Guid key, CancellationToken ct)
    {
        if (_byKey.TryGetValue((type, key), out var tracked))
            return tracked.State == SqlEntryState.Deleted || tracked.IsSoftDeleting ? null : tracked.Entity;
        return await SqlRecordReaders.ReadAsync(this, type, key, ct).ConfigureAwait(false);
    }
}
