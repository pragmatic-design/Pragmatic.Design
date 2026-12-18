namespace Showcase.Catalog.Properties.Queries;

/// <summary>
///     The properties by their display name (<c>[HasDisplayName]</c>, #1136), ordered by the name in the caller's language
///     (<c>Accept-Language</c>), then its language, then <c>en</c>: a property whose pattern has no translation in the caller's language sorts by
///     the fallback's.
/// </summary>
[Query<Property, PropertyNameDto>]
[Endpoint(HttpVerb.Get, "api/properties/names")]
[RequirePermission(CatalogPermissions.Property.Read)]
public partial class SearchPropertyNamesQuery
{
    [Filter(Operator = FilterOperator.StartsWith)]
    public string? Code { get; init; }

    [Sort(MapTo = "DisplayName", ByLabel = true)]
    public SortDirection? NameSort { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
