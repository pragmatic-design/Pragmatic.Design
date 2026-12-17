using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Freezing;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     <c>[Freezable]</c> on the documents engine (<see cref="FrozenWriteJudge" />), as <c>SqlUnitOfWork</c>'s: a frozen record's changed members are
///     its changed fields; a child's parent is the tracked document when the unit of work holds it, else a read through the parent's repository
///     (<see cref="DocFreezeReaders" />). A bypass can be recorded only when a phase keeps the audit trail
///     (<see cref="IDocSavePhase.RecordsFrozenWrites" />), and goes to the phases with the save.
/// </summary>
public sealed partial class DocUnitOfWork
{
    private async Task<IReadOnlyList<FrozenWriteBypass>> JudgeFreezeAsync(DateTimeOffset now, CancellationToken ct)
    {
        // A snapshot: reading a parent tracks it, and the entries cannot change under an enumeration.
        var writes = _entries.Where(e => e.State != DocEntryState.Unchanged).Select(Describe).ToList();
        if (writes.Count == 0)
            return [];

        var judge = new FrozenWriteJudge(_currentUser, _phases.Any(p => p.RecordsFrozenWrites), ParentIsFrozenAsync);
        return await judge.JudgeAsync(writes, now, ct).ConfigureAwait(false);
    }

    private static FrozenWrite Describe(DocEntry entry)
    {
        var kind = entry.State switch
        {
            DocEntryState.Added => FrozenWriteKind.Added,
            DocEntryState.Deleted => FrozenWriteKind.Deleted,
            _ => FrozenWriteKind.Modified,
        };
        if (entry.Entity is not IFreezable || kind != FrozenWriteKind.Modified)
            return new FrozenWrite(entry.Entity, kind, entry.OriginalIsFrozen, []);

        var mask = entry.ChangedFields();
        var members = entry.Tracker.Members;
        var changed = new List<string>();
        for (var i = 0; i < members.Length && i < 64; i++)
        {
            if ((mask & (1UL << i)) != 0)
                changed.Add(members[i]);
        }

        return new FrozenWrite(entry.Entity, kind, entry.OriginalIsFrozen, changed);
    }

    private async ValueTask<bool> ParentIsFrozenAsync(Type type, Guid key, CancellationToken ct)
    {
        var parent = _byKey.TryGetValue((type, key), out var tracked)
            ? tracked.Entity
            : await DocFreezeReaders.ReadAsync(this, type, key, ct).ConfigureAwait(false);
        return parent is IFreezable { IsFrozen: true };
    }
}
