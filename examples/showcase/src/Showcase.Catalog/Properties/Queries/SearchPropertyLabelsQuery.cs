namespace Showcase.Catalog.Properties.Queries;

/// <summary>
///     The properties with the labels of their segment and category, in the caller's language (<c>Accept-Language</c>), read with the
///     property: filtered and ordered by those labels, not by the keys behind them.
/// </summary>
[Query<Property, PropertyLabelsDto>]
[Endpoint(HttpVerb.Get, "api/properties/labels")]
[RequirePermission(CatalogPermissions.Property.Read)]
public partial class SearchPropertyLabelsQuery
{
    [Filter]
    public string? Code { get; init; }

    [Filter(MapTo = "Segment", ByLabel = true)]
    public string? SegmentLabel { get; init; }

    [Sort(MapTo = "Segment", ByLabel = true)]
    public SortDirection? SegmentLabelSort { get; init; }

    [Sort(MapTo = "CategoryId", ByLabel = true)]
    public SortDirection? CategoryLabelSort { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
