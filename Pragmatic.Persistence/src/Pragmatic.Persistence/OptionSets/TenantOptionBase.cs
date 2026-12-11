using Pragmatic.Internationalization.Types;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.OptionSets;

/// <summary>
///     Base class of the option table the generator writes per boundary where an entity declares <see cref="TenantOptionsAttribute" />:
///     one row per option of a set, owned by the tenant that wrote it, unique on its tenant, set and key.
/// </summary>
/// <remarks>
///     The class EF Core maps. Where the Sql or documents engine persists the boundary, the generated table declares the same members
///     itself, so the generated operations read the same names whichever engine stores the rows.
/// </remarks>
public abstract class TenantOptionBase : IEntity, ITenantEntity
{
    /// <summary>The key of the row, the column the boundary's schema names for it.</summary>
    public Guid PersistenceId { get; set; } = Guid.CreateVersion7();

    /// <summary>The key as the operations and the wire name it; not a column of its own.</summary>
    public Guid Id { get => PersistenceId; set => PersistenceId = value; }

    /// <inheritdoc />
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The set the option belongs to, as <see cref="TenantOptionsAttribute.Set" /> names it.</summary>
    public string Set { get; set; } = string.Empty;

    /// <summary>What the member stores and the wire carries; unique within the tenant's set.</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The label, per language.</summary>
    public LocalizedString Label { get; set; } = new();

    /// <summary>False keeps the option on the rows that hold it and refuses it on a write that would choose it.</summary>
    public bool Active { get; set; } = true;

    /// <summary>The option's place in its set, ascending.</summary>
    public int Order { get; set; }
}
