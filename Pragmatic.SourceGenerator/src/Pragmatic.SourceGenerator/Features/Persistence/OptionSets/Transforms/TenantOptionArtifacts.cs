using System.Collections.Generic;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Templates;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The files of a boundary's option table, for the engine that persists the boundary: EF Core's (the class on <c>TenantOptionBase</c>, its
///     configuration and repository) or the Sql and documents engines' (a Pragmatic <c>[Entity]</c> declaring its members, which the engines
///     also bind against, as they bind a trait's child). Around it on both: the tenant's filter, the check a mutation calls, the DTO and the
///     list query, and with Actions the operations that manage the options and their permissions.
/// </summary>
internal static class TenantOptionArtifacts
{
    /// <summary>The files where an engine persists the table; the same files go to the engines' binding.</summary>
    public static IEnumerable<Artifact> ForEngine(TenantOptionTableModel table, bool tenantScoped, bool withActions)
    {
        var columns = TenantOptionColumns.Columns().AsImmutableArray();
        if (tenantScoped)
            columns = columns.Insert(0, TenantOptionColumns.Tenant);
        // [Unique] on a tenant entity is led by TenantId already, unless it asks to be global: naming it here put it in the key twice.
        EquatableArray<string> unique = ["Set", "Key"];
        yield return new TraitEngineEntityTemplate(new TraitEngineEntityModel(table.Namespace, table.TypeName, Parent: null, IsSoftDelete: false,
            ConcurrencyAware: false, columns, unique, EquatableArray<TraitEngineReferenceModel>.Empty, "[TenantOptions]", EquatableArray<string>.Empty)
        {
            IsTenantScoped = tenantScoped,
            BelongsTo = table.BoundaryFullTypeName,
        }).RenderOutput();
        foreach (var artifact in AroundTheTable(table, tenantScoped, withActions, declaresItsSort: true))
            yield return artifact;
    }

    /// <summary>The files where EF Core persists the table.</summary>
    public static IEnumerable<Artifact> ForEfCore(TenantOptionTableModel table, bool tenantScoped, bool withActions, EfCoreProvider provider)
    {
        yield return new TenantOptionEntityTemplate(table).RenderOutput();
        yield return new TenantOptionEntityConfigTemplate(table).RenderOutput();
        yield return TraitRepositories.Repository(table.TypeName, table.Namespace, table.BoundaryFullTypeName, table.BoundaryName,
            isSoftDelete: false, provider, table.Trigger, key: "PersistenceId");
        foreach (var artifact in AroundTheTable(table, tenantScoped, withActions, declaresItsSort: false))
            yield return artifact;
    }

    private static IEnumerable<Artifact> AroundTheTable(TenantOptionTableModel table, bool tenantScoped, bool withActions, bool declaresItsSort)
    {
        foreach (var filter in EntityShapeArtifacts.Filters(TenantOptionModels.Shape(table, tenantScoped)))
            yield return filter;
        yield return new TenantOptionCheckTemplate(table).RenderOutput();
        yield return new TenantOptionDtoTemplate(table).RenderOutput();
        yield return new TenantOptionListQueryTemplate(table, declaresItsSort).RenderOutput();
        if (!withActions)
            yield break;

        yield return new TenantOptionActionTemplate(table, create: true).RenderOutput();
        yield return new TenantOptionActionTemplate(table, create: false).RenderOutput();
        yield return new TenantOptionPermissionsTemplate(table).RenderOutput();
    }
}
