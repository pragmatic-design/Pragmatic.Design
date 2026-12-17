using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Pragmatic.Audit;
using Pragmatic.Audit.EFCore;
using Pragmatic.Identity;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Freezing;

namespace Pragmatic.Persistence.EFCore.Interceptors;

/// <summary>
///     <c>[Freezable]</c> on EF Core: refuses a save that changes a frozen record or a child frozen with it, stamps a freeze, and records in the
///     audit trail a write the bypass let through (<see cref="FrozenWriteJudge" />).
/// </summary>
/// <remarks>
///     <para>
///         First among the interceptors: it judges the save as the caller made it, before the soft delete turns a removal into a flag and the
///         stamps fill their columns. A refusal throws before anything is written.
///     </para>
///     <para>
///         The bypass entry is added to the context being saved, so it commits with the write it records. A context that does not map the
///         trail's tables cannot record one, and then there is no bypass.
///     </para>
/// </remarks>
public sealed class FreezeInterceptor(TimeProvider timeProvider, ICurrentUser? currentUser = null) : SaveChangesInterceptor
{
    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        // The parents are read with Find, which completes synchronously on this path: the judgement never waits on anything here.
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

    private async ValueTask JudgeAsync(DbContextEventData eventData, bool sync, CancellationToken ct)
    {
        if (eventData.Context is not { } db)
            return;

        // A snapshot: reading a parent tracks it, and the tracker cannot change under an enumeration.
        var writes = SaveEntries.All(eventData)
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Select(Describe)
            .ToList();
        if (writes.Count == 0)
            return;

        var canRecord = db.Model.FindEntityType(typeof(AuditEntry)) is not null;
        var judge = new FrozenWriteJudge(currentUser, canRecord, (type, key, token) => ParentIsFrozenAsync(db, type, key, sync, token));
        var now = timeProvider.GetUtcNow();
        var bypasses = await judge.JudgeAsync(writes, now, ct).ConfigureAwait(false);
        foreach (var bypass in bypasses)
        {
            AuditEntryStaging.Stage(db, AuditedChange.FrozenWrite(bypass.EntityType, bypass.EntityId, bypass.FrozenType, bypass.FrozenId,
                bypass.Permission, now, currentUser), timeProvider);
        }
    }

    private static FrozenWrite Describe(EntityEntry entry)
    {
        var kind = entry.State switch
        {
            EntityState.Added => FrozenWriteKind.Added,
            EntityState.Deleted => FrozenWriteKind.Deleted,
            _ => FrozenWriteKind.Modified,
        };
        if (entry.Entity is not IFreezable)
            return new FrozenWrite(entry.Entity, kind, WasFrozen: false, []);

        var wasFrozen = kind != FrozenWriteKind.Added && entry.Property(nameof(IFreezable.IsFrozen)).OriginalValue is true;
        if (kind != FrozenWriteKind.Modified)
            return new FrozenWrite(entry.Entity, kind, wasFrozen, []);

        var changed = entry.Properties.Where(p => p.IsModified).Select(p => p.Metadata.Name).ToList();
        foreach (var complex in entry.ComplexProperties)
        {
            if (complex.Properties.Any(p => p.IsModified))
                changed.Add(complex.Metadata.Name);
        }

        return new FrozenWrite(entry.Entity, kind, wasFrozen, changed);
    }

    /// <summary>The parent through the context: the tracked row when there is one, else a read under the context's filters.</summary>
    private static async ValueTask<bool> ParentIsFrozenAsync(DbContext db, Type type, Guid key, bool sync, CancellationToken ct)
    {
        var parent = sync ? db.Find(type, key) : await db.FindAsync(type, [key], ct).ConfigureAwait(false);
        return parent is IFreezable { IsFrozen: true };
    }
}
