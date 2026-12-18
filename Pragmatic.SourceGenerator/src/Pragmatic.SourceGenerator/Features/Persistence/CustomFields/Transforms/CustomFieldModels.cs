using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Traits.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>
///     The models the other features build the definitions table's plumbing from: its place in the boundary's DbContext and schema, and what the
///     filter templates read of it. A generator does not see the classes it writes itself, so each is handed over here, as the option table's are.
/// </summary>
internal static class CustomFieldModels
{
    /// <summary>
    ///     The table as the boundary's DbContext and schema see it: keyed on <c>PersistenceId</c>, unique on its tenant, entity type and field id,
    ///     filtered by the tenant where it is tenant-scoped.
    /// </summary>
    public static TraitEntityInfo EntityInfo(CustomFieldTableModel table, bool tenantScoped) => new()
    {
        TypeName = table.TypeName,
        Namespace = table.Namespace,
        BoundaryName = table.BoundaryName,
        TraitKind = "CustomFieldDefinition",
        IsSoftDelete = false,
        UniqueColumns = "TenantId,EntityType,FieldId",
        IsTenantEntity = tenantScoped,
    };

    /// <summary>What the filter templates read of the table: its name and whether it belongs to a tenant.</summary>
    public static EntityMetadataModel Shape(CustomFieldTableModel table, bool tenantScoped) => new()
    {
        TypeName = table.TypeName,
        FullTypeName = table.FullTypeName,
        Namespace = table.Namespace,
        IdType = "System.Guid",
        Accessibility = "public",
        IsValid = true,
        IsFromReference = false,
        BoundaryName = table.BoundaryName,
        BoundaryTypeFullName = table.BoundaryFullTypeName,
        IsTenantEntity = tenantScoped,
    };
}
