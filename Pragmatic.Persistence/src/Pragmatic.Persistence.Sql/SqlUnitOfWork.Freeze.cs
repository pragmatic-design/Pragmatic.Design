using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Freezing;
using Pragmatic.Persistence.Sql.Writing;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     <c>[Freezable]</c> on the Sql engine (<see cref="FrozenWriteJudge" />): what EF Core's <c>FreezeInterceptor</c> does, on the unit of work's
///     entries.
/// </summary>
/// <remarks>
///     <para>
///         A frozen record's changed members are its changed columns, an owned member's columns counted as the member. A child's parent is the
///         tracked row when the unit of work holds it, else a read through the parent's repository (<see cref="SqlFreezeReaders" />), under the
///         caller's filters.
///     </para>
///     <para>
///         A bypass can be recorded only when a phase keeps the audit trail (<see cref="ISqlSavePhase.RecordsFrozenWrites" />): the bypasses go to
///         the phases with the save, and are written in its batch.
///     </para>
/// </remarks>
public sealed partial class SqlUnitOfWork
{
    private async Task<IReadOnlyList<FrozenWriteBypass>> JudgeFreezeAsync(DateTimeOffset now, CancellationToken ct)
    {
        var dialect = Session.Dialect;
        // A snapshot: reading a parent tracks it, and the entries cannot change under an enumeration.
        var writes = _entries.Where(e => e.State != SqlEntryState.Unchanged).Select(e => Describe(e, dialect)).ToList();
        if (writes.Count == 0)
            return [];

        var judge = new FrozenWriteJudge(_currentUser, _phases.Any(p => p.RecordsFrozenWrites), ParentIsFrozenAsync);
        return await judge.JudgeAsync(writes, now, ct).ConfigureAwait(false);
    }

    private static FrozenWrite Describe(SqlEntry entry, SqlDialect dialect)
    {
        var kind = entry.State switch
        {
            SqlEntryState.Added => FrozenWriteKind.Added,
            SqlEntryState.Deleted => FrozenWriteKind.Deleted,
            _ => FrozenWriteKind.Modified,
        };
        if (entry.Entity is not IFreezable || kind != FrozenWriteKind.Modified)
            return new FrozenWrite(entry.Entity, kind, entry.OriginalIsFrozen, []);

        return new FrozenWrite(entry.Entity, kind, entry.OriginalIsFrozen, SqlSnapshots.ChangedMembers(entry.Entity, entry.ChangedColumns(dialect)));
    }

    private async ValueTask<bool> ParentIsFrozenAsync(Type type, Guid key, CancellationToken ct)
    {
        var parent = _byKey.TryGetValue((type, key), out var tracked)
            ? tracked.Entity
            : await SqlFreezeReaders.ReadAsync(this, type, key, ct).ConfigureAwait(false);
        return parent is IFreezable { IsFrozen: true };
    }
}
