using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

/// <summary>
///     The definitions table of a boundary whose entities declare <c>[HasCustomFields]</c>: one per boundary, beside the boundary's class, and the
///     names of what the generator writes around it. Every name derives from the boundary alone, as the option table's do.
/// </summary>
/// <param name="Namespace">The boundary's namespace; the entity's when the assembly has no boundary to name.</param>
/// <param name="BoundaryName">The boundary's short name (<c>Catalog</c>); null without a boundary.</param>
/// <param name="BoundaryFullTypeName">The boundary's type, without <c>global::</c>; null without a boundary.</param>
internal sealed record CustomFieldTableModel(string Namespace, string? BoundaryName, string? BoundaryFullTypeName)
{
    private string Prefix => BoundaryName ?? "App";

    /// <summary>The table (<c>CatalogCustomFieldDefinition</c>).</summary>
    public string TypeName => NamingHelper.AppendSuffix(Prefix, "CustomFieldDefinition");

    /// <summary>The table, fully qualified without <c>global::</c>.</summary>
    public string FullTypeName => Qualify(TypeName);

    /// <summary>Where the saves read the table and the option sets (<c>CatalogCustomFieldSource</c>).</summary>
    public string SourceTypeName => NamingHelper.AppendSuffix(Prefix, "CustomFieldSource");

    /// <summary>The permission constants (<c>CatalogCustomFieldPermissions</c>).</summary>
    public string PermissionsTypeName => NamingHelper.AppendSuffix(Prefix, "CustomFieldPermissions");

    /// <summary>The read DTO of a definition (<c>CatalogCustomFieldDefinitionDto</c>).</summary>
    public string DtoTypeName => NamingHelper.AppendSuffix(TypeName, "Dto");

    /// <summary>The action that defines a field (<c>CreateCatalogCustomFieldDefinitionAction</c>).</summary>
    public string CreateActionTypeName => $"Create{TypeName}Action";

    /// <summary>The action that changes a definition, its id and kind aside (<c>UpdateCatalogCustomFieldDefinitionAction</c>).</summary>
    public string UpdateActionTypeName => $"Update{TypeName}Action";

    /// <summary>The query that lists an entity type's definitions (<c>ListCatalogCustomFieldDefinitionsQuery</c>).</summary>
    public string ListQueryTypeName => $"List{TypeName}sQuery";

    /// <summary>The action that answers a form: the fields the caller may read, each saying if it is writable (<c>GetCatalogCustomFieldFormAction</c>).</summary>
    public string FormActionTypeName => $"Get{Prefix}CustomFieldFormAction";

    /// <summary>The group of the boundary's interface the operations are published under.</summary>
    public string SubBoundaryName => "CustomFields";

    /// <summary>The route the operations are published under (<c>/api/catalog/custom-fields</c>).</summary>
    public string Route => $"/api/{(BoundaryName ?? "v1").ToLowerInvariant()}/custom-fields";

    /// <summary>Who may list the definitions and read a form.</summary>
    public string ReadPermission => PermissionPrefix + "custom-fields.read";

    /// <summary>Who may define a field and change a definition.</summary>
    public string ManagePermission => PermissionPrefix + "custom-fields.manage";

    private string PermissionPrefix => (BoundaryName is null ? "app" : PermissionNaming.ToKebabCase(BoundaryName)) + ".";

    /// <summary>The trigger written in the header of each generated file.</summary>
    public string Trigger => $"[HasCustomFields] in {BoundaryName ?? Namespace}";

    private string Qualify(string typeName) => string.IsNullOrEmpty(Namespace) ? typeName : $"{Namespace}.{typeName}";
}
