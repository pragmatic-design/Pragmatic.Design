namespace Showcase.Catalog.Entities;

/// <summary>
/// A hierarchical category for organizing properties (e.g. Resort > Beach Resort > Luxury Beach).
/// Demonstrates [GenerateHierarchy] for recursive CTE queries (GetDescendants, GetAncestors), and a
/// lookup that retires a row without deleting it: <see cref="IsActive" />.
/// </summary>
[Entity]
[SoftDelete]
[Lookup(Active = nameof(IsActive))]
[Relation.ManyToOne<Category>.WithNavigation("Parent", Required = false)]
[GenerateHierarchy]
public partial class Category : IEntity
{
    [Required]
    [LogicKey]
    [Autocomplete]
    public string Name { get; private set; } = "";

    public string? Description { get; private set; }

    /// <summary>Depth level in the hierarchy (0 = root).</summary>
    [DefaultValue(0)]
    public int Level { get; private set; }

    /// <summary>Materialized path for fast subtree queries (e.g. "/root/parent/child").</summary>
    public string Path { get; private set; } = "/";

    /// <summary>
    /// Whether a property may still be put in this category. A retired one stays on the properties that
    /// already have it, and a write that sets it is refused with <c>validation.option.inactive</c>.
    /// </summary>
    [DefaultValue(true)]
    public bool IsActive { get; private set; } = true;
}
