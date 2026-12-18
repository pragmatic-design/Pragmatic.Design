using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Traits.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     The models the other features build the pattern table's plumbing from: its place in the boundary's DbContext and schema, and what the
///     filter templates read of it, as the custom field table's are handed over.
/// </summary>
internal static class DisplayNameModels
{
    /// <summary>The table as the boundary's DbContext and schema see it: keyed on <c>PersistenceId</c>, filtered by the tenant where tenant-scoped.</summary>
    public static TraitEntityInfo EntityInfo(DisplayNameTableModel table, bool tenantScoped) => new()
    {
        TypeName = table.TypeName,
        Namespace = table.Namespace,
        BoundaryName = table.BoundaryName,
        TraitKind = "DisplayNamePattern",
        IsSoftDelete = false,
        IsTenantEntity = tenantScoped,
    };

    /// <summary>What the filter templates read of the table: its name and whether it belongs to a tenant.</summary>
    public static EntityMetadataModel Shape(DisplayNameTableModel table, bool tenantScoped) => new()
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
