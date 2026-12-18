using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

/// <summary>A boundary's definitions table, with what its source reads and serves.</summary>
/// <param name="Table">The table's names.</param>
/// <param name="TenantScoped">Whether its rows belong to a tenant.</param>
/// <param name="Entities">The boundary's <c>[HasCustomFields]</c> entities, fully qualified without <c>global::</c>: the types the source serves.</param>
/// <param name="OptionTableFullTypeName">
///     The boundary's option table (<c>[TenantOptions]</c>), fully qualified without <c>global::</c>, where a choice's option set is looked up; null
///     when the boundary has none.
/// </param>
internal sealed record CustomFieldBoundaryModel(
    CustomFieldTableModel Table,
    bool TenantScoped,
    EquatableArray<string> Entities,
    string? OptionTableFullTypeName);
