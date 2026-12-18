using Pragmatic.SourceGen;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;

/// <summary>A boundary's <c>[HasDisplayName]</c> entities and their pattern table.</summary>
/// <param name="Table">The pattern table.</param>
/// <param name="TenantScoped">Any of the entities belongs to a tenant: the patterns do too.</param>
/// <param name="Entities">The entities, ordered by name; none with a problem.</param>
internal sealed record DisplayNameBoundaryModel(DisplayNameTableModel Table, bool TenantScoped, EquatableArray<DisplayNameEntityModel> Entities);
