using Pragmatic.Persistence.DisplayNames;

namespace Showcase.Catalog.Entities;

// The name each tenant composes for its properties from a pattern of the catalog's CatalogDisplayNamePattern table, per category and language,
// written by the database on every save and recomputed when a pattern or the category it reads changes. A part of its own because the documents
// engine cannot compose a name in the database (PRAG3116): its variant leaves this file out.
[HasDisplayName("@Code @Name")]
[ClassifiedBy("CategoryId")]
public partial class Property;
