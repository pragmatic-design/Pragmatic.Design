using Pragmatic.Persistence.CustomFields;

namespace Showcase.Catalog.Entities;

// The fields each tenant adds to its properties, defined in the catalog's CatalogCustomFieldDefinition table and judged at every save. A part
// of its own because the documents engine does not judge custom field values (PRAG3115): its variant leaves this file out.
[HasCustomFields]
public partial class Property;
