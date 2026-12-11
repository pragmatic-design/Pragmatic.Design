namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>A member a mutation writes whose options a tenant edits: the check its boundary's table offers, and the set to look the key up in.</summary>
/// <param name="CheckFullTypeName">The table's check (<c>Showcase.Catalog.CatalogOptionCheck</c>), without <c>global::</c>.</param>
/// <param name="Set">The set the member's <c>[TenantOptions]</c> names.</param>
internal sealed record TenantOptionCheckModel(string CheckFullTypeName, string Set);
