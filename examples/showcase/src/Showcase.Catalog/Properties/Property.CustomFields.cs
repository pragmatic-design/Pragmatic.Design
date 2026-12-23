using Pragmatic.Persistence.CustomFields;

namespace Showcase.Catalog.Entities;

// The fields each tenant adds to its properties, defined in the catalog's CatalogCustomFieldDefinition table and judged at every save, on every
// engine (#1135, #1149). A part of its own, as the mutations' and the summary's are, so the feature reads in one place.
[HasCustomFields]
public partial class Property;
