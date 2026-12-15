namespace Showcase.Catalog.Amenities.Actions;

/// <summary>
/// Creates the amenity with this name, or updates the one that has it: an upsert by the domain key, the
/// <c>[LogicKey]</c> on <c>Amenity.Name</c>.
///
/// Demonstrates: <c>IBulkRepository&lt;T&gt;.UpsertByLogicKeyAsync</c>, injected as the interface. The
/// concrete repository is not something an action can ask for (a field of <c>Amenity.Repository</c> is
/// PRAG0419), and before the member existed the only ways in were a read followed by an insert or an update
/// written by hand, or the repository resolved from <c>IServiceProvider</c>. On EF Core it is one MERGE or
/// ON CONFLICT on the key's columns; on the Sql and documents engines a read by the key, then the insert or
/// the update, in one transaction.
/// </summary>
[DomainAction]
[Endpoint(HttpVerb.Put, "api/amenities/by-name/{name}")]
[ApiSummary("Create or update an amenity by name")]
[ApiTags("Amenities")]
[RequirePermission(CatalogPermissions.Amenity.Update)]
public partial class UpsertAmenityByNameAction : DomainAction<int>
{
    private IBulkRepository<Amenity> _amenities = null!;

    /// <summary>The amenity's domain key.</summary>
    public required string Name { get; init; }

    /// <summary>The icon the amenity shows.</summary>
    public required string IconName { get; init; }

    public override async Task<Result<int, IError>> Execute(CancellationToken ct = default)
    {
        var amenity = Amenity.Create(AmenityCategory.Spa);
        amenity.SetName(Name);
        amenity.SetIconName(IconName);
        return await _amenities.UpsertByLogicKeyAsync(amenity, ct).ConfigureAwait(false);
    }
}
