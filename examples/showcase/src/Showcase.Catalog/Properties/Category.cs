namespace Showcase.Catalog.Entities;

/// <summary>
/// A hierarchical category for organizing properties (e.g. Resort > Beach Resort > Luxury Beach).
/// Demonstrates [GenerateHierarchy] for recursive CTE queries (GetDescendants, GetAncestors), and a
/// lookup that retires a row without deleting it: <see cref="IsActive" />, and that a DTO shows by its
/// <see cref="Title" />, in the caller's language.
/// </summary>
[Entity]
[SoftDelete]
[Lookup(Active = nameof(IsActive), Label = nameof(Title))]
[Relation.ManyToOne<Category>.WithNavigation("Parent", Required = false)]
[GenerateHierarchy]
public partial class Category : IEntity
{
    [Required]
    [LogicKey]
    [Autocomplete]
    public string Name { get; private set; } = "";

    public string? Description { get; private set; }

    /// <summary>
    /// What a category is shown as, in each language: the label a DTO member marked
    /// <c>[OptionLabel("CategoryId")]</c> reads. <see cref="Name" /> stays the key a person types.
    /// </summary>
    public LocalizedString Title { get; private set; } = new();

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
