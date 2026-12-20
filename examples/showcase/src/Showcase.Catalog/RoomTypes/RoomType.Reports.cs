using Pragmatic.Persistence.ReportQueries;

namespace Showcase.Catalog.Entities;

// What a report query may read of a room type: its rooms and rate, and the country of its property, one reference away: the join is
// the property's, with the property's tenancy, so a group by country holds the caller's rows only.
[Reportable("TotalRooms")]
[Reportable("BaseRate")]
[Reportable("Property.Country")]
public partial class RoomType;
