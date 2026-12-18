namespace Showcase.Catalog.Dtos;

/// <summary>A property and the name the database composed for it from its tenant's pattern (<c>[HasDisplayName]</c>, #1136).</summary>
[MapFrom<Property>]
[GenerateProjection]
public partial class PropertyNameDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public LocalizedString DisplayName { get; init; } = new();
}
