namespace Showcase.Catalog.Facilities.Queries;

/// <summary>
///     Reads a facility with its inspections, the collection projected in the same statement.
/// </summary>
/// <remarks>
///     The row-visibility fixture (#1143) reads it to ask whether a rule on <see cref="Inspection" /> reaches a collection projected under a
///     facility, and not only a query whose root is an inspection.
/// </remarks>
[Query<Facility, FacilityDetailDto>(Single = true)]
[Endpoint(HttpVerb.Get, "api/catalog/facilities/{id}/detail")]
[RequirePermission(CatalogPermissions.Facility.Read)]
public partial class GetFacilityDetailQuery
{
    [Filter(MapTo = "PersistenceId")]
    public Guid Id { get; init; }
}
