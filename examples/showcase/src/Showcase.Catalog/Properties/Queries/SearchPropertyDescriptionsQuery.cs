namespace Showcase.Catalog.Properties.Queries;

/// <summary>
///     The properties' descriptions, read through the DTO's projection: the text in the caller's content language and every translation
///     beside it.
/// </summary>
[Query<Property, PropertyDescriptionDto>]
[Endpoint(HttpVerb.Get, "api/properties/descriptions")]
[RequirePermission(CatalogPermissions.Property.Read)]
public partial class SearchPropertyDescriptionsQuery
{
    [Filter]
    public string? Code { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
