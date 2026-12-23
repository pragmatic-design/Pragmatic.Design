using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Engines;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Documents;

/// <summary>
///     One entity a <see cref="DocUnitOfWork" /> tracks: the entity, its state, the snapshot of its fields as they were read or last saved (what
///     tells a modified document from an unchanged one, and which fields a MongoDB <c>$set</c> writes), and the tenant and soft-delete flag as
///     they were read, as <c>SqlEntry</c> keeps them.
/// </summary>
public sealed class DocEntry : ISaveEntry
{
    internal DocEntry(object entity, DocEntryState state)
    {
        Entity = entity;
        State = state;
        Tracker = DocTrackers.For(entity.GetType());
        if (state == DocEntryState.Added)
            return;
        Snapshot = Tracker.Snapshot(entity);
        OriginalTenantId = (entity as ITenantEntity)?.TenantId;
        OriginalIsDeleted = entity is ISoftDelete { IsDeleted: true };
        OriginalIsFrozen = entity is IFreezable { IsFrozen: true };
        OriginalCustomFields = (entity as IHasCustomFields)?.CustomFields?.Clone();
        OriginalAuditValues = (entity as IAuditedEntity)?.AuditValues();
    }

    public object Entity { get; }

    public DocEntryState State { get; internal set; }

    internal DocTracker Tracker { get; }

    /// <summary>The fields as the database holds them; null for an added entity.</summary>
    internal object?[]? Snapshot { get; private set; }

    /// <summary>The tenant the entity was read with (an <see cref="ITenantEntity" />).</summary>
    public string? OriginalTenantId { get; private set; }

    /// <summary>The soft-delete flag the entity was read with (an <see cref="ISoftDelete" />).</summary>
    public bool OriginalIsDeleted { get; private set; }

    /// <summary>The freeze the entity was read with (an <see cref="IFreezable" />): what a save of a frozen record is refused on.</summary>
    public bool OriginalIsFrozen { get; private set; }

    /// <summary>
    ///     The custom field values the entity was read with (an <see cref="IHasCustomFields" />), a copy: what a save judges the values it writes
    ///     against, since the entity's own instance is changed in place, as <c>SqlEntry</c> keeps them. Null for an added entity.
    /// </summary>
    public CustomFieldValues? OriginalCustomFields { get; private set; }

    /// <summary>
    ///     The values of the history's members (an <see cref="IAuditedEntity" />) as the entity was read or last saved, as <c>SqlEntry</c> keeps
    ///     them. Null for an added entity.
    /// </summary>
    public object?[]? OriginalAuditValues { get; private set; }

    /// <summary>A modified <see cref="ISoftDelete" /> whose flag goes from false to true: a delete, for the lifecycle events and the audit log.</summary>
    public bool IsSoftDeleting => State == DocEntryState.Modified && Entity is ISoftDelete { IsDeleted: true } && !OriginalIsDeleted;

    /// <summary>The check that the caller may write the document, for an entity staged without being read through the unit of work; null otherwise.</summary>
    internal Func<CancellationToken, Task<bool>>? Visible { get; set; }

    bool ISaveEntry.IsAdded => State == DocEntryState.Added;

    bool ISaveEntry.IsModified => State == DocEntryState.Modified;

    bool ISaveEntry.IsDeleted => State == DocEntryState.Deleted;

    void ISaveEntry.DeleteAsModified() => State = DocEntryState.Modified;

    /// <summary>Every field as changed: an entity attached as modified (<c>Update</c> on one never read), whose stored values are not known.</summary>
    internal void ForgetSnapshot() => Snapshot = null;

    /// <summary>The fields the save writes for a modified entity: all of them when the snapshot is not known.</summary>
    internal ulong ChangedFields() => Snapshot is null ? ulong.MaxValue : Tracker.Changed(Entity, Snapshot);

    /// <summary>After a successful save: what the document now holds becomes the snapshot.</summary>
    internal void Saved()
    {
        State = DocEntryState.Unchanged;
        Snapshot = Tracker.Snapshot(Entity);
        OriginalTenantId = (Entity as ITenantEntity)?.TenantId;
        OriginalIsDeleted = Entity is ISoftDelete { IsDeleted: true };
        OriginalIsFrozen = Entity is IFreezable { IsFrozen: true };
        OriginalCustomFields = (Entity as IHasCustomFields)?.CustomFields?.Clone();
        OriginalAuditValues = (Entity as IAuditedEntity)?.AuditValues();
        Visible = null;
        if (Entity is IChangeTracking tracking)
        {
            tracking.ResetModifiedProperties();
            tracking.IsNew = false;
        }
    }
}
