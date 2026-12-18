using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>
///     The pattern table of a boundary whose entities declare <c>[HasDisplayName]</c>: one per boundary, beside the boundary's class, and the
///     names of what the generator writes around it. Every name derives from the boundary alone, as the custom field table's do.
/// </summary>
/// <param name="Namespace">The boundary's namespace; the entity's when the assembly has no boundary to name.</param>
/// <param name="BoundaryName">The boundary's short name (<c>Catalog</c>); null without a boundary.</param>
/// <param name="BoundaryFullTypeName">The boundary's type, without <c>global::</c>; null without a boundary.</param>
internal sealed record DisplayNameTableModel(string Namespace, string? BoundaryName, string? BoundaryFullTypeName)
{
    private string Prefix => BoundaryName ?? "App";

    /// <summary>The table (<c>CatalogDisplayNamePattern</c>).</summary>
    public string TypeName => NamingHelper.AppendSuffix(Prefix, "DisplayNamePattern");

    /// <summary>The table, fully qualified without <c>global::</c>.</summary>
    public string FullTypeName => Qualify(TypeName);

    /// <summary>The table's name in the database, plural as every entity's: <c>CatalogDisplayNamePatterns</c>.</summary>
    public string TableName => StringHelper.Pluralize(TypeName);

    /// <summary>The statements, their registration, the recompute and the triggers (<c>CatalogDisplayNames</c>).</summary>
    public string StatementsTypeName => NamingHelper.AppendSuffix(Prefix, "DisplayNames");

    /// <summary>The job that recomputes the boundary's names after a pattern changes (<c>RecomputeCatalogDisplayNamesJob</c>).</summary>
    public string JobTypeName => $"Recompute{StatementsTypeName}Job";

    /// <summary>The permission constants (<c>CatalogDisplayNamePermissions</c>).</summary>
    public string PermissionsTypeName => NamingHelper.AppendSuffix(Prefix, "DisplayNamePermissions");

    /// <summary>The read DTO of a pattern (<c>CatalogDisplayNamePatternDto</c>).</summary>
    public string DtoTypeName => NamingHelper.AppendSuffix(TypeName, "Dto");

    /// <summary>The action that writes a tenant's pattern for an entity type, category and language (<c>SetCatalogDisplayNamePatternAction</c>).</summary>
    public string SetActionTypeName => $"Set{TypeName}Action";

    /// <summary>The query that lists an entity type's patterns (<c>ListCatalogDisplayNamePatternsQuery</c>).</summary>
    public string ListQueryTypeName => $"List{TypeName}sQuery";

    /// <summary>The group of the boundary's interface the operations are published under.</summary>
    public string SubBoundaryName => "DisplayNames";

    /// <summary>The route the operations are published under (<c>/api/catalog/display-names</c>).</summary>
    public string Route => $"/api/{(BoundaryName ?? "v1").ToLowerInvariant()}/display-names";

    /// <summary>Who may list the patterns.</summary>
    public string ReadPermission => PermissionPrefix + "display-names.read";

    /// <summary>Who may write a pattern.</summary>
    public string ManagePermission => PermissionPrefix + "display-names.manage";

    private string PermissionPrefix => (BoundaryName is null ? "app" : PermissionNaming.ToKebabCase(BoundaryName)) + ".";

    /// <summary>The trigger written in the header of each generated file.</summary>
    public string Trigger => $"[HasDisplayName] in {BoundaryName ?? Namespace}";

    private string Qualify(string typeName) => string.IsNullOrEmpty(Namespace) ? typeName : $"{Namespace}.{typeName}";
}
