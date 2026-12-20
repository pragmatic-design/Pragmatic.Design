using Pragmatic.Persistence.ReportQueries;

namespace Showcase.Catalog;

// The catalogue's report queries: an administrator writes a grouping of properties as data at /api/catalog/reports, publishes it, and a
// dashboard runs it, within the tenant's limits and over the rows the caller may see.
[EnableReportQueries]
public partial class CatalogBoundary;
