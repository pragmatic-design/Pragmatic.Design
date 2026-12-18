using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Pragmatic.Persistence.Associations;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     <c>[Associates&lt;TParent, TChild&gt;]</c> on EF Core: refuses a link the pairs do not allow, applies each pair's policy to a record the save
///     deletes, and removes the links a delete cascades to in the same save (<see cref="AssociationWriteJudge" />).
/// </summary>
/// <remarks>
///     After the freeze and before the soft delete: a delete is judged as the caller made it, and a cascaded link is removed early enough for the
///     soft delete to turn it into a flag, as it does any other removal. A refusal throws before anything is written.
/// </remarks>
public sealed class AssociationInterceptor : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        // Every read completes synchronously on this path (Find, ToList, Any): the judgement never waits on anything here.
        JudgeAsync(eventData, sync: true, CancellationToken.None).AsTask().GetAwaiter().GetResult();
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await JudgeAsync(eventData, sync: false, cancellationToken).ConfigureAwait(false);
        return await base.SavingChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask JudgeAsync(DbContextEventData eventData, bool sync, CancellationToken ct)
    {
        if (eventData.Context is not { } db || !AssociationRules.Any)
            return;

        // A snapshot: a read tracks what it returns, and the tracker cannot change under an enumeration.
        var writes = SaveEntries.All(eventData)
            .Select(Describe)
            .Where(static w => w is not null)
            .Select(static w => w!.Value)
            .ToList();
        if (writes.Count == 0)
            return;

        var cascaded = await new AssociationWriteJudge(new EfAssociationStore(db, sync)).JudgeAsync(writes, ct).ConfigureAwait(false);
        foreach (var link in cascaded)
            db.Remove(link);
    }

    /// <summary>The row as the judge reads it; null for one the save does not write. Setting a soft delete's flag is a removal.</summary>
    private static AssociationWrite? Describe(EntityEntry entry) => entry.State switch
    {
        EntityState.Added => new AssociationWrite(entry.Entity, AssociationWriteKind.Added),
        EntityState.Deleted => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        EntityState.Modified when entry.Entity is ISoftDelete { IsDeleted: true }
                                  && entry.Property(nameof(ISoftDelete.IsDeleted)).OriginalValue is false
            => new AssociationWrite(entry.Entity, AssociationWriteKind.Removed),
        EntityState.Modified => new AssociationWrite(entry.Entity, AssociationWriteKind.Modified),
        _ => null,
    };
}
