using Pragmatic.Persistence.ReportQueries;

namespace Showcase.Catalog.Entities;

// What a report query may read of a property: its place, its rating, when it was registered ([Auditable] writes CreatedAt), and its
// category by key: Category is a [Lookup], read from the cache and not from the database, so its name is not a member a query can group by.
// The segment is the tenant's commercial classification, offered only to whoever may read it.
[Reportable("Country")]
[Reportable("City")]
[Reportable("StarRating")]
[Reportable("IsActive")]
[Reportable("CreatedAt")]
[Reportable("CategoryId")]
[Reportable("Segment", ReadPermission = "reports.property-segment.read")]
public partial class Property;
