namespace Showcase.Catalog.Dtos;

/// <summary>A facility with its inspections, projected in one query: what a caller reads beside a row it may see (#1143).</summary>
[MapFrom<Facility>]
[GenerateProjection]
public partial class FacilityDetailDto
{
    public Guid Id { get; init; }

    public string Name { get; init; } = "";

    /// <summary>A setter, not <c>init</c>: the Sql engine assigns a projected collection after it reads the rows (PRAG3002).</summary>
    public List<InspectionLineDto> Inspections { get; set; } = [];
}
