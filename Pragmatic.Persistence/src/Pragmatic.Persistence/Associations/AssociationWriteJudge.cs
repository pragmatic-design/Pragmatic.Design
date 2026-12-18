using System.Diagnostics.CodeAnalysis;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.Repository;

namespace Pragmatic.Persistence.Associations;

/// <summary>
///     The associations' decision on a save, the same for every engine (<see cref="AssociatesAttribute{TParent, TChild}" />): each engine describes
///     its rows (<see cref="AssociationWrite" />) and reads through its own <see cref="IAssociationStore" />, and this refuses, or names the links
///     a delete takes with it.
/// </summary>
/// <remarks>
///     <para>
///         <b>A link added or changed</b> is refused when its pair is not declared, when a side's record is not found (deleted, outside the caller's
///         filters, or never written), when a side is frozen, and, for a link with a period, when another link of the same records and role
///         overlaps it. A link the save removes is not judged.
///     </para>
///     <para>
///         <b>A record the save removes</b> applies each pair's policy for its side: a pair that refuses throws while the record has a link the save
///         does not remove too; one that cascades returns its links, for the engine to remove in the same save; one that hides leaves them.
///     </para>
///     <para>
///         A refusal is an <see cref="AssociationError" /> thrown in a <see cref="PersistenceRuleViolationException" /> before anything is written.
///     </para>
/// </remarks>
/// <param name="store">The engine's reads, under the caller's filters.</param>
public sealed class AssociationWriteJudge(IAssociationStore store)
{
    /// <summary>
    ///     Judges the save's rows: throws the first refusal, and returns the links the save must remove with the records it deletes (empty when none).
    /// </summary>
    public async ValueTask<IReadOnlyList<IAssociation>> JudgeAsync(IEnumerable<AssociationWrite> writes, CancellationToken ct)
    {
        Ensure.Ensure.ThrowIfNull(writes);
        if (!AssociationRules.Any)
            return [];

        var all = writes as IReadOnlyCollection<AssociationWrite> ?? writes.ToList();
        var removedLinks = new HashSet<object>(all.Where(w => w is { Kind: AssociationWriteKind.Removed, Entity: IAssociation }).Select(w => w.Entity),
            ReferenceEqualityComparer.Instance);
        List<IAssociation>? cascaded = null;
        foreach (var write in all)
        {
            if (write.Kind != AssociationWriteKind.Removed && write.Entity is IAssociation link && AssociationRules.For(write.Entity.GetType()) is { } rule)
                await JudgeLinkAsync(link, rule, ct).ConfigureAwait(false);
            else if (write.Kind == AssociationWriteKind.Removed)
                cascaded = await ApplyDeleteAsync(write.Entity, removedLinks, cascaded, ct).ConfigureAwait(false);
        }

        return cascaded ?? (IReadOnlyList<IAssociation>)[];
    }

    private async ValueTask JudgeLinkAsync(IAssociation link, AssociationRule rule, CancellationToken ct)
    {
        var associationType = rule.AssociationType.Name;
        if (rule.PairOf(link.ParentType, link.ChildType) is not { } pair)
            throw Refused(AssociationRefusal.PairNotDeclared, associationType, $"{link.ParentType} → {link.ChildType}", "");

        await JudgeSideAsync(pair.ParentType, pair.ParentName, link.ParentId, associationType, ct).ConfigureAwait(false);
        await JudgeSideAsync(pair.ChildType, pair.ChildName, link.ChildId, associationType, ct).ConfigureAwait(false);
        if (rule.Overlaps is { } overlaps && await overlaps(store, link, ct).ConfigureAwait(false))
            throw Refused(AssociationRefusal.Overlapping, associationType, pair.ChildName, link.ChildId.ToString());
    }

    private async ValueTask JudgeSideAsync([DynamicallyAccessedMembers(IAssociationStore.EntityMembers)] Type type, string name, Guid key, string associationType, CancellationToken ct)
    {
        var record = key == Guid.Empty ? null : await store.FindRecordAsync(type, key, ct).ConfigureAwait(false);
        if (record is null)
            throw Refused(AssociationRefusal.RecordNotFound, associationType, name, key.ToString());
        if (record is IFreezable { IsFrozen: true })
            throw Refused(AssociationRefusal.RecordFrozen, associationType, name, key.ToString());
    }

    private async ValueTask<List<IAssociation>?> ApplyDeleteAsync(object record, HashSet<object> removedLinks, List<IAssociation>? cascaded, CancellationToken ct)
    {
        if (record is not IEntity keyed)
            return cascaded;

        foreach (var (rule, pair, side) in AssociationRules.LinkingTo(record.GetType()))
        {
            var policy = pair.OnDeleted(side);
            if (policy == AssociationDelete.Hide)
                continue;

            var links = await rule.LinksOf(store, side, pair.NameOf(side), keyed.PersistenceId, ct).ConfigureAwait(false);
            foreach (var link in links)
            {
                // Only the links of this pair: a record on both sides of two pairs is asked about each.
                if (removedLinks.Contains(link) || !string.Equals(Other(link, side), pair.NameOf(Opposite(side)), StringComparison.Ordinal))
                    continue;
                if (policy == AssociationDelete.Refuse)
                    throw Refused(AssociationRefusal.StillLinked, rule.AssociationType.Name, pair.NameOf(side), keyed.PersistenceId.ToString());

                removedLinks.Add(link);
                (cascaded ??= []).Add(link);
            }
        }

        return cascaded;
    }

    private static string Other(IAssociation link, AssociationSide side) => side == AssociationSide.Parent ? link.ChildType : link.ParentType;

    private static AssociationSide Opposite(AssociationSide side) => side == AssociationSide.Parent ? AssociationSide.Child : AssociationSide.Parent;

    private static PersistenceRuleViolationException Refused(AssociationRefusal reason, string associationType, string recordType, string recordId)
        => new(new AssociationError { Reason = reason, AssociationType = associationType, RecordType = recordType, RecordId = recordId });
}
