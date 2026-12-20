using Pragmatic.Persistence.Connections;

namespace Showcase.Catalog.Properties.Queries;

/// <summary>
///     The properties whose code starts with a prefix, read from the primary (<c>[ReadFromPrimary]</c>, #1146): a caller about to choose a code
///     checks it against every property already written, not against a replica that may not have the latest one yet.
/// </summary>
[Query<Property, PropertySummaryDto>]
[Endpoint(HttpVerb.Get, "api/properties/codes")]
[RequirePermission(CatalogPermissions.Property.Read)]
[ReadFromPrimary]
public partial class FindPropertyCodesQuery
{
    [Filter(Operator = FilterOperator.StartsWith)]
    public string? Code { get; init; }

    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}
