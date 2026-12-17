namespace Showcase.Catalog.Entities;

// An amenity is frozen and unfrozen through the scaffolded pair: POST /api/catalog/amenities/{id}/freeze and /unfreeze, each under its own
// permission (catalog.amenity.freeze, catalog.amenity.unfreeze). The rest of the amenity's operations are written by hand.
[Resource("amenities", Capabilities = ResourceCapabilities.Freeze)]
public partial class Amenity;
