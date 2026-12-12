namespace Showcase.Catalog.Properties.Queries;

/// <summary>
///     The properties with the label of their segment, in the caller's language (<c>Accept-Language</c>), read with the property.
/// </summary>
[Query<Property, PropertySegmentDto>]
[Endpoint(HttpVerb.Get, "api/properties/segments")]
[RequirePermission(CatalogPermissions.Property.Read)]
public partial class SearchPropertySegmentsQuery
{
    [Filter]
    public string? Code { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
