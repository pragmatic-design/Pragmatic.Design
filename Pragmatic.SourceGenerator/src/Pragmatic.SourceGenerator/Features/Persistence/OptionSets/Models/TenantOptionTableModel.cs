using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

/// <summary>
///     The option table of a boundary whose entities declare <c>[TenantOptions]</c>: one per boundary, beside the boundary's class, and the
///     names of what the generator writes around it. Every name derives from the boundary alone, so the mutation that checks a key and the
///     feature that writes the table agree without reading each other.
/// </summary>
/// <param name="Namespace">The boundary's namespace; the entity's when the assembly has no boundary to name.</param>
/// <param name="BoundaryName">The boundary's short name (<c>Catalog</c>); null without a boundary.</param>
/// <param name="BoundaryFullTypeName">The boundary's type, without <c>global::</c>; null without a boundary.</param>
internal sealed record TenantOptionTableModel(string Namespace, string? BoundaryName, string? BoundaryFullTypeName)
{
    private string Prefix => BoundaryName ?? "App";

    /// <summary>The table (<c>CatalogOption</c>).</summary>
    public string TypeName => NamingHelper.AppendSuffix(Prefix, "Option");

    /// <summary>The table, fully qualified without <c>global::</c>.</summary>
    public string FullTypeName => Qualify(TypeName);

    /// <summary>The static class a mutation calls to look a key up (<c>CatalogOptionCheck</c>).</summary>
    public string CheckTypeName => NamingHelper.AppendSuffix(TypeName, "Check");

    /// <summary>The check, fully qualified without <c>global::</c>.</summary>
    public string CheckFullTypeName => Qualify(CheckTypeName);

    /// <summary>The permission constants (<c>CatalogOptionPermissions</c>).</summary>
    public string PermissionsTypeName => NamingHelper.AppendSuffix(TypeName, "Permissions");

    /// <summary>The read DTO (<c>CatalogOptionDto</c>).</summary>
    public string DtoTypeName => NamingHelper.AppendSuffix(TypeName, "Dto");

    /// <summary>The action that adds an option (<c>CreateCatalogOptionAction</c>).</summary>
    public string CreateActionTypeName => $"Create{TypeName}Action";

    /// <summary>The action that changes an option's label, state or order (<c>UpdateCatalogOptionAction</c>).</summary>
    public string UpdateActionTypeName => $"Update{TypeName}Action";

    /// <summary>The query that lists the options of a set (<c>ListCatalogOptionsQuery</c>).</summary>
    public string ListQueryTypeName => $"List{TypeName}sQuery";

    /// <summary>The group of the boundary's interface the operations are published under.</summary>
    public string SubBoundaryName => "Options";

    /// <summary>The route the operations are published under (<c>/api/catalog/options</c>).</summary>
    public string Route => $"/api/{(BoundaryName ?? "v1").ToLowerInvariant()}/options";

    /// <summary>Who may list the options of a set.</summary>
    public string ReadPermission => PermissionPrefix + "options.read";

    /// <summary>Who may add an option and change one.</summary>
    public string ManagePermission => PermissionPrefix + "options.manage";

    private string PermissionPrefix => (BoundaryName is null ? "app" : PermissionNaming.ToKebabCase(BoundaryName)) + ".";

    /// <summary>The trigger written in the header of each generated file.</summary>
    public string Trigger => $"[TenantOptions] in {BoundaryName ?? Namespace}";

    private string Qualify(string typeName) => string.IsNullOrEmpty(Namespace) ? typeName : $"{Namespace}.{typeName}";
}
