using Pragmatic.Persistence.OptionSets;

namespace Showcase.Catalog.Dtos;

/// <summary>
///     A property with the labels of what it was filed under, in the caller's language: its segment, as the tenant wrote it under
///     <c>/api/catalog/options</c>, and its category, as the lookup's <see cref="Category.Title" /> says.
/// </summary>
/// <remarks>
///     Both labels are read by the query that reads the property, from the table that holds them. <c>FromEntity</c> on a property already
///     in memory leaves them null: the tables are not in memory.
/// </remarks>
[MapFrom<Property>]
[GenerateProjection]
public partial class PropertyLabelsDto
{
    public Guid Id { get; init; }
    public string Code { get; init; } = "";
    public string? Segment { get; init; }

    [OptionLabel("Segment")]
    public string? SegmentLabel { get; init; }

    public Guid? CategoryId { get; init; }

    [OptionLabel("CategoryId")]
    public string? CategoryLabel { get; init; }
}
