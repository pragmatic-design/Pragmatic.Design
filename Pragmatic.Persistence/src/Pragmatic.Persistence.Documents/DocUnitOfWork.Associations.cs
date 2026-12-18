using Pragmatic.Persistence.Associations;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     <c>[Associates&lt;TParent, TChild&gt;]</c> on the documents engine (<see cref="AssociationWriteJudge" />), as <c>SqlUnitOfWork</c>'s: a side is
///     the tracked document when the unit of work holds it, else a read through its repository (<see cref="DocRecordReaders" />); the links are read
///     through the association's repository (<see cref="DocSpecificationReaders" />). A link a delete cascades to is removed here, as the caller's
///     own removal would be, and the soft delete rules then see it.
/// </summary>
public sealed partial class DocUnitOfWork
{
    private async Task JudgeAssociationsAsync(CancellationToken ct)
    {
        if (!AssociationRules.Any)
            return;

        // A snapshot: a read tracks what it returns, and the entries cannot change under an enumeration.
        var writes = _entries.Where(e => e.State != DocEntryState.Unchanged).Select(DescribeLink).ToList();
        if (writes.Count == 0)
            return;

        var cascaded = await new AssociationWriteJudge(new DocAssociationStore(this)).JudgeAsync(writes, ct).ConfigureAwait(false);
        foreach (var link in cascaded)
        {
            // Read through the repository, so tracked: a soft-deleted one changes its flags, which makes it modified as the save's detection would.
            Remove(link, static _ => Task.FromResult(true));
            if (EntryOf(link) is { State: DocEntryState.Unchanged } entry && entry.ChangedFields() != 0)
                entry.State = DocEntryState.Modified;
        }
    }

    private static AssociationWrite DescribeLink(DocEntry entry) => entry.State switch
    {
        DocEntryState.Added => new AssociationWrite(entry.Entity, AssociationWriteKind.Added),
        DocEntryState.Deleted => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        _ when entry.IsSoftDeleting => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        _ => new AssociationWrite(entry.Entity, AssociationWriteKind.Modified),
    };

    /// <summary>The record of a side: the tracked document when there is one (none when the save deletes it), else a read under the caller's filters.</summary>
    internal async ValueTask<object?> AssociationSideAsync(Type type, Guid key, CancellationToken ct)
    {
        if (_byKey.TryGetValue((type, key), out var tracked))
            return tracked.State == DocEntryState.Deleted || tracked.IsSoftDeleting ? null : tracked.Entity;
        return await DocRecordReaders.ReadAsync(this, type, key, ct).ConfigureAwait(false);
    }
}
