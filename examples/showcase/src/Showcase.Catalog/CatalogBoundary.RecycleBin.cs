namespace Showcase.Catalog;

// What the catalogue deleted, listed at /api/catalog/recycle-bin and purged a month later. A part of its own, so that an engine which
// cannot restore every type the bin would list leaves the bin out instead of listing rows it cannot give back.
[RecycleBin(RetentionDays = 30)]
public partial class CatalogBoundary;
