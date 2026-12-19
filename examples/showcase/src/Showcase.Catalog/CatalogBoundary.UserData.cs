using Pragmatic.Persistence.UserData;

namespace Showcase.Catalog;

// The users' profile data of the catalogue: saved grid layouts, each user's own or shared with a role, at /api/catalog/user-data, and applied
// to the properties grid when a request names one.
[EnableUserData]
public partial class CatalogBoundary;
