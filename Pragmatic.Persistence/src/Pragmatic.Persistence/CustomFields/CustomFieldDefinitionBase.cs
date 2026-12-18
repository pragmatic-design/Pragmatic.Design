using Pragmatic.Internationalization.Types;
using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Entity;
using Pragmatic.Persistence.OptionSets;

namespace Pragmatic.Persistence.CustomFields;

/// <summary>
///     Base class of the definitions table the generator writes per boundary where an entity declares <see cref="HasCustomFieldsAttribute" />:
///     one row per field, owned by the tenant that defined it, unique on its tenant, entity type and field id.
/// </summary>
/// <remarks>
///     The class EF Core maps. Where the Sql engine persists the boundary, the generated table declares the same members itself, as the option
///     table does (<see cref="TenantOptionBase" />).
/// </remarks>
public abstract class CustomFieldDefinitionBase : IEntity, ITenantEntity
{
    /// <summary>The key of the row, the column the boundary's schema names for it.</summary>
    public Guid PersistenceId { get; set; } = Guid.CreateVersion7();

    /// <summary>The key as the operations and the wire name it; not a column of its own.</summary>
    public Guid Id { get => PersistenceId; set => PersistenceId = value; }

    /// <inheritdoc />
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The entity the field belongs to, by its type's name in the boundary (<c>"Customer"</c>).</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>The key of the value in the entity's column; restricted to <see cref="CustomFieldIds" />' alphabet and never renamed.</summary>
    public string FieldId { get; set; } = string.Empty;

    /// <summary>What the field holds.</summary>
    public CustomFieldKind Kind { get; set; }

    /// <summary>The label a user reads, per language.</summary>
    public LocalizedString Label { get; set; } = new();

    /// <summary>Whether a row must hold a value: checked when a row is added, and when a save changes its values.</summary>
    public bool Required { get; set; }

    /// <summary>
    ///     A <see cref="CustomFieldKind.Choice" />'s own options, in order. Empty when the field chooses from <see cref="OptionSet" /> instead.
    /// </summary>
    public CustomFieldOptions Options { get; set; } = new();

    /// <summary>
    ///     The boundary's option set a <see cref="CustomFieldKind.Choice" /> chooses from (a <see cref="TenantOptionsAttribute" /> set, by name),
    ///     when it has no options of its own.
    /// </summary>
    public string? OptionSet { get; set; }

    /// <summary>The field's place among the entity's fields, ascending.</summary>
    public int Order { get; set; }

    /// <summary>The permission a caller needs to read the value; null for whoever reads the entity.</summary>
    public string? ReadPermission { get; set; }

    /// <summary>The permission a caller needs to change the value; null for whoever writes the entity.</summary>
    public string? WritePermission { get; set; }
}
