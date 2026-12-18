using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.CustomFields;
using Pragmatic.Persistence.Engines;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.Sql;

/// <summary>
///     One entity a <see cref="SqlUnitOfWork" /> tracks: the entity, its state, and the snapshot of its columns as they were read or last saved
///     (what tells a modified entity from an unchanged one). The tenant and the soft-delete flag as they were read are kept beside it: a save
///     reverts a tenant transfer and tells a soft delete from an update, as EF Core's original values let its interceptors do.
/// </summary>
public sealed class SqlEntry : ISaveEntry
{
    private static readonly object Unknown = new(); // a column value no row holds: every column of an entity attached as modified differs from it

    internal SqlEntry(object entity, SqlEntryState state, SqlDialect dialect)
    {
        Entity = entity;
        State = state;
        if (state == SqlEntryState.Added)
            return;
        Snapshot = SqlSnapshots.Take(entity, dialect);
        OriginalTenantId = (entity as ITenantEntity)?.TenantId;
        OriginalIsDeleted = entity is ISoftDelete { IsDeleted: true };
        OriginalIsFrozen = entity is IFreezable { IsFrozen: true };
        OriginalCustomFields = (entity as IHasCustomFields)?.CustomFields?.Clone();
        OriginalAuditValues = (entity as IAuditedEntity)?.AuditValues();
    }

    public object Entity { get; }

    public SqlEntryState State { get; internal set; }

    /// <summary>The columns as the database holds them; null for an added entity.</summary>
    internal object?[]? Snapshot { get; private set; }

    /// <summary>The tenant the entity was read with (an <see cref="ITenantEntity" />).</summary>
    public string? OriginalTenantId { get; private set; }

    /// <summary>The soft-delete flag the entity was read with (an <see cref="ISoftDelete" />).</summary>
    public bool OriginalIsDeleted { get; private set; }

    /// <summary>The freeze the entity was read with (an <see cref="IFreezable" />): what a save of a frozen record is refused on.</summary>
    public bool OriginalIsFrozen { get; private set; }

    /// <summary>
    ///     The custom field values the entity was read with (an <see cref="IHasCustomFields" />), a copy: what a save judges the values it writes
    ///     against, since the entity's own instance is changed in place. Null for an added entity.
    /// </summary>
    public CustomFieldValues? OriginalCustomFields { get; private set; }

    /// <summary>
    ///     The values of the history's members (an <see cref="IAuditedEntity" />) as the entity was read or last saved: what the audit phase
    ///     compares the written ones with, field by field. Null for an added entity.
    /// </summary>
    public object?[]? OriginalAuditValues { get; private set; }

    /// <summary>A modified <see cref="ISoftDelete" /> whose flag goes from false to true: a delete, for the lifecycle events and the audit log.</summary>
    public bool IsSoftDeleting => State == SqlEntryState.Modified && Entity is ISoftDelete { IsDeleted: true } && !OriginalIsDeleted;

    /// <summary>The check that the caller may write the row, for an entity staged without being read through the unit of work; null otherwise.</summary>
    internal Func<CancellationToken, Task<bool>>? Visible { get; set; }

    /// <summary>
    ///     The children each one-to-many collection held when the entity was read or last saved: what tells a child removed from it, as a
    ///     row's snapshot tells a changed column. Null until the unit of work remembers the entity's graph.
    /// </summary>
    internal Dictionary<SqlCollection, List<SqlEntry>>? Members { get; set; }

    /// <summary>The collections a read of the row loaded, by property: a link of keys changes only a collection whose contents are known.</summary>
    internal HashSet<string>? Loaded { get; set; }

    /// <summary>The rows each loaded many-to-many side was linked to, by key: what the next save compares the side's links with.</summary>
    internal Dictionary<SqlCollection, Dictionary<object, object>>? Links { get; set; }

    bool ISaveEntry.IsAdded => State == SqlEntryState.Added;

    bool ISaveEntry.IsModified => State == SqlEntryState.Modified;

    bool ISaveEntry.IsDeleted => State == SqlEntryState.Deleted;

    void ISaveEntry.DeleteAsModified() => State = SqlEntryState.Modified;

    /// <summary>Every column as changed: an entity attached as modified (<c>Update</c> on one never read), whose stored values are not known.</summary>
    internal void ForgetSnapshot() => Snapshot = Array.ConvertAll(Snapshot!, static _ => Unknown);

    /// <summary>The columns the save writes for a modified entity.</summary>
    internal ulong ChangedColumns(SqlDialect dialect) => SqlSnapshots.ChangedColumns(Entity, Snapshot!, dialect);

    /// <summary>After a successful save: what the row now holds becomes the snapshot.</summary>
    internal void Saved(SqlDialect dialect)
    {
        State = SqlEntryState.Unchanged;
        Snapshot = SqlSnapshots.Take(Entity, dialect);
        OriginalTenantId = (Entity as ITenantEntity)?.TenantId;
        OriginalIsDeleted = Entity is ISoftDelete { IsDeleted: true };
        OriginalIsFrozen = Entity is IFreezable { IsFrozen: true };
        OriginalCustomFields = (Entity as IHasCustomFields)?.CustomFields?.Clone();
        OriginalAuditValues = (Entity as IAuditedEntity)?.AuditValues();
        Visible = null;
        if (Entity is global::Pragmatic.Persistence.Entity.IChangeTracking tracking) // Pragmatic's: the enclosing namespace has the Sql engine's own
        {
            tracking.ResetModifiedProperties();
            tracking.IsNew = false;
        }
    }
}
