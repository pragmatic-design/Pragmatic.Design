namespace Showcase.Catalog.Amenities.Mutations;

/// <summary>
/// Restores a soft-deleted amenity.
/// Demonstrates: a restore with no route of its own — the catalog's recycle bin is where it is called from
/// (<c>POST /api/catalog/recycle-bin/Amenity/{id}/restore</c>), and this is what the bin calls.
/// </summary>
[Mutation(Mode = MutationMode.Restore)]
[RequirePermission(CatalogPermissions.Amenity.Restore)]
public partial class RestoreAmenityMutation : Mutation<Amenity>
{
    public required Guid Id { get; init; }
}
