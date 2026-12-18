using Pragmatic.MultiTenancy;
using Pragmatic.Persistence.Entity;

namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     A tenant's display name pattern for one entity type, in one language, for one category or for every category: the row the generated
///     <c>{Boundary}DisplayNamePattern</c> maps on EF Core. The statements of each <c>[HasDisplayName]</c> entity read these columns by name.
/// </summary>
public abstract class DisplayNamePatternBase : IEntity, ITenantEntity
{
    /// <summary>The row's key.</summary>
    public Guid PersistenceId { get; set; } = Guid.CreateVersion7();

    /// <summary>The row's key, as every entity names it.</summary>
    public Guid Id { get => PersistenceId; set => PersistenceId = value; }

    /// <summary>The tenant the pattern belongs to; empty in a boundary of no tenant.</summary>
    public string TenantId { get; set; } = string.Empty;

    /// <summary>The entity type the pattern names, by its short name (<c>Property</c>).</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>The <c>[ClassifiedBy]</c> value the pattern applies to, in lower case; null for every category.</summary>
    public string? Category { get; set; }

    /// <summary>The language the pattern writes the name in (<c>it</c>).</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The pattern's parts as JSON (<c>DisplayNamePatterns.ToJson</c>), which every dialect expands in order.</summary>
    public string Parts { get; set; } = string.Empty;
}
