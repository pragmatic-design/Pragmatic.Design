namespace Showcase.Catalog.Entities;

// A deleted property comes back through the scaffolded restore: POST /api/properties/{id}/restore, under its own permission
// (catalog.property.restore), refused while a parent is deleted or while a live property holds its code. The rest of the property's
// operations are written by hand. A part of its own because the documents engine refuses the restore (PRAG3112): it cascades into room types.
[Resource("properties", Capabilities = ResourceCapabilities.Restore)]
public partial class Property;
