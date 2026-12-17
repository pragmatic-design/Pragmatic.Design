namespace Showcase.Catalog.Properties.Mutations;

/// <summary>
/// Restores a soft-deleted category.
/// Demonstrates: a restore with no route of its own — the catalog's recycle bin is where it is called from, and it refuses while the
/// parent category is still deleted.
/// </summary>
[Mutation(Mode = MutationMode.Restore)]
[RequirePermission(CatalogPermissions.Category.Restore)]
public partial class RestoreCategoryMutation : Mutation<Category>
{
    public required Guid Id { get; init; }
}
