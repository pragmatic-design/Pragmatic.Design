namespace Showcase.Catalog.Dtos;

/// <summary>An inspection as a line of its facility's detail.</summary>
[MapFrom<Inspection>]
[GenerateProjection]
public partial class InspectionLineDto
{
    public Guid Id { get; init; }

    public string Note { get; init; } = "";
}
