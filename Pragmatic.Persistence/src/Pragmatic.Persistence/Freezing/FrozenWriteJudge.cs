using Pragmatic.Identity;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Repository;

namespace Pragmatic.Persistence.Freezing;

/// <summary>
///     The freeze's decision on a save, the same for every engine: each engine describes its rows (<see cref="FrozenWrite" />) and reads a
///     parent's state its own way, and this refuses, stamps and lets through.
/// </summary>
/// <remarks>
///     <para>
///         <b>A frozen record refuses every change</b> but its members marked <c>[EditableWhenFrozen]</c>, the freeze's own stamps, and the
///         columns the save stamps itself (who and when updated, the version). A delete, a soft delete and a change of tenant are changes like
///         any other. <b>A child frozen with its parent</b> (<see cref="FrozenParentRule" />) refuses to be added, changed or removed while the
///         parent is frozen.
///     </para>
///     <para>
///         <b>A refusal is <see cref="FrozenRecordError" /></b>, thrown in a <see cref="PersistenceRuleViolationException" /> before anything
///         is written. A caller holding the frozen type's <c>WriteFrozen</c> permission writes anyway, when the boundary has an audit trail to
///         record it in (<paramref name="canRecordBypass" />): the write is returned as a <see cref="FrozenWriteBypass" />, for the engine to
///         hand to the trail in the same save. Without a trail there is no bypass.
///     </para>
///     <para>
///         <b>The freeze stamps itself</b>: a record that goes from not frozen to frozen gets <c>FrozenAt</c> and <c>FrozenBy</c>; one that goes
///         back loses them.
///     </para>
///     <para>
///         A row already soft-deleted and now removed is not judged: that is the retention purge erasing what was deleted, and a frozen
///         record could only have been deleted past the freeze, which the trail already holds.
///     </para>
/// </remarks>
/// <param name="currentUser">Whose write it is: the stamp's author, and the holder of the bypass permission or not.</param>
/// <param name="canRecordBypass">Whether the save can record a bypass in an audit trail, in its own transaction.</param>
/// <param name="parentIsFrozen">Whether the record of the given type and key is frozen, read by the engine under the caller's filters.</param>
public sealed class FrozenWriteJudge(
    ICurrentUser? currentUser,
    bool canRecordBypass,
    Func<Type, Guid, CancellationToken, ValueTask<bool>> parentIsFrozen)
{
    /// <summary>The members a frozen record changes whatever it declares: the freeze's stamps, and the ones the save writes itself.</summary>
    private static readonly HashSet<string> s_alwaysWritable = new(StringComparer.Ordinal)
    {
        nameof(IFreezable.IsFrozen), nameof(IFreezable.FrozenAt), nameof(IFreezable.FrozenBy),
        nameof(IAuditable.UpdatedAt), nameof(IAuditable.UpdatedBy), "RowVersion",
    };

    /// <summary>
    ///     Judges the save's rows: stamps the freezes, throws the first refusal, and returns the writes a bypass let through (empty when none).
    /// </summary>
    public async ValueTask<IReadOnlyList<FrozenWriteBypass>> JudgeAsync(IEnumerable<FrozenWrite> writes, DateTimeOffset now, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(writes);
        List<FrozenWriteBypass>? bypasses = null;
        foreach (var write in writes)
        {
            if (write.Kind == FrozenWriteKind.Deleted && write.Entity is ISoftDelete { IsDeleted: true })
                continue;

            if (write.Entity is IFreezable freezable && FreezeRules.For(write.Entity.GetType()) is { } rule)
            {
                if (write.WasFrozen && ChangesTheFrozenRecord(write, rule))
                    Refuse(write.Entity, write.Entity.GetType(), KeyOf(write.Entity), rule, ref bypasses);
                Stamp(freezable, write, now);
            }

            if (!FreezeRules.HasParentRules)
                continue;

            foreach (var parent in FreezeRules.ParentsOf(write.Entity.GetType()))
            {
                if (parent.ParentKey(write.Entity) is not { } key || key == Guid.Empty || !await parentIsFrozen(parent.ParentType, key, ct).ConfigureAwait(false))
                    continue;
                if (FreezeRules.For(parent.ParentType) is { } parentRule)
                    Refuse(write.Entity, parent.ParentType, key, parentRule, ref bypasses);
            }
        }

        return bypasses ?? (IReadOnlyList<FrozenWriteBypass>)[];
    }

    private static bool ChangesTheFrozenRecord(FrozenWrite write, FreezeRule rule)
    {
        if (write.Kind != FrozenWriteKind.Modified)
            return true;
        foreach (var member in write.ChangedMembers)
        {
            if (!s_alwaysWritable.Contains(member) && !rule.EditableWhenFrozen.Contains(member))
                return true;
        }

        return false;
    }

    /// <summary>Lets the write through for a caller holding the bypass, when the save can record it; refuses it otherwise.</summary>
    private void Refuse(object written, Type frozenType, Guid frozenId, FreezeRule frozenRule, ref List<FrozenWriteBypass>? bypasses)
    {
        if (canRecordBypass && currentUser?.Authorization.HasPermission(frozenRule.WriteFrozenPermission) == true)
        {
            (bypasses ??= []).Add(new FrozenWriteBypass(written.GetType().Name, KeyOf(written).ToString(), frozenType.Name, frozenId.ToString(),
                frozenRule.WriteFrozenPermission));
            return;
        }

        throw new PersistenceRuleViolationException(new FrozenRecordError
        {
            EntityType = written.GetType().Name,
            FrozenType = frozenType.Name,
            FrozenId = frozenId.ToString(),
        });
    }

    private void Stamp(IFreezable freezable, FrozenWrite write, DateTimeOffset now)
    {
        if (freezable.IsFrozen && !write.WasFrozen)
        {
            freezable.FrozenAt = now;
            freezable.FrozenBy = currentUser?.IdOrNull();
        }
        else if (!freezable.IsFrozen && write.WasFrozen)
        {
            freezable.FrozenAt = null;
            freezable.FrozenBy = null;
        }
    }

    private static Guid KeyOf(object entity) => entity is IEntity keyed ? keyed.PersistenceId : Guid.Empty;
}
