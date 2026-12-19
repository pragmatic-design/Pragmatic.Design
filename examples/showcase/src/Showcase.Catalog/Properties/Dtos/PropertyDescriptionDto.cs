namespace Showcase.Catalog.Dtos;

/// <summary>
/// A property's description as a projection reads it, on every engine: the text in the caller's content
/// language, and every translation beside it.
/// </summary>
/// <remarks>
/// <see cref="PropertyDetailDto" /> is read with <c>FromEntity</c> by its endpoint, so no route ran its
/// projection: this one is read through <see cref="Properties.Queries.SearchPropertyDescriptionsQuery" />, whose
/// projection each engine runs its own way.
/// </remarks>
[MapFrom<Property>]
[GenerateProjection]
public partial class PropertyDescriptionDto
{
    public string Code { get; init; } = "";

    /// <summary>The description in the caller's content language (<c>X-Content-Language</c>), with its fallback.</summary>
    public string Description { get; init; } = "";

    /// <summary>Every translation of the description.</summary>
    [MapProperty("Description")]
    public LocalizedString? Descriptions { get; init; }
}
