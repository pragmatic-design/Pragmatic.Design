namespace Showcase.Catalog.Inspections.Mutations;

/// <summary>Records an inspection of a facility: written by hand because the scaffolded create carries no foreign key.</summary>
[Mutation(Mode = MutationMode.Create)]
[Endpoint(HttpVerb.Post, "api/catalog/inspections")]
[RequirePermission(CatalogPermissions.Inspection.Create)]
[ReturnsDto<InspectionLineDto>]
public partial class CreateInspectionMutation : Mutation<Inspection>
{
    public required Guid FacilityId { get; init; }
    public required string Note { get; init; }
    public required Guid OrganizationId { get; init; }
    public Guid? SiteId { get; init; }
    public required Guid DepartmentId { get; init; }
}
