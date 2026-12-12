using Pragmatic.Persistence.OptionSets;

namespace Showcase.Catalog.Dtos;

/// <summary>
///     A property with the label of its segment, in the caller's language: the label the tenant wrote for the key under
///     <c>/api/catalog/options</c>.
/// </summary>
/// <remarks>
///     The label is read by the query that reads the property, from the boundary's option table, so it is the label of the caller's tenant
///     for that key. <c>FromEntity</c> on a property already in memory leaves it null: the table is not in memory.
/// </remarks>
[MapFrom<Property>]
[GenerateProjection]
public partial class PropertySegmentDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string? Segment { get; init; }

    [OptionLabel("Segment")]
    public string? SegmentLabel { get; init; }
}
