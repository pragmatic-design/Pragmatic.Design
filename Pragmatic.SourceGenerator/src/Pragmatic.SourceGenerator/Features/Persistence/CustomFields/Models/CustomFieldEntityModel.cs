namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;

/// <summary>An entity that declares <c>[HasCustomFields]</c>, and the definitions table of its boundary.</summary>
/// <param name="FullTypeName">The entity, fully qualified without <c>global::</c>.</param>
/// <param name="IsTenantScoped">
///     The entity is <c>ITenantEntity</c>: its rows belong to a tenant, and so must the fields it holds. The table is tenant-scoped when any of its
///     boundary's entities is.
/// </param>
/// <param name="Table">The boundary's definitions table.</param>
internal sealed record CustomFieldEntityModel(string FullTypeName, bool IsTenantScoped, CustomFieldTableModel Table);
