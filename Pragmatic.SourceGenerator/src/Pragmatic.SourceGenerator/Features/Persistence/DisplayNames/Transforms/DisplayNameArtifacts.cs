using System.Collections.Generic;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Templates;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>
///     The files of a boundary's display names, for the engine that persists the boundary: the pattern table as EF Core maps it (the class on
///     <c>DisplayNamePatternBase</c>, its configuration and repository) or as the Sql engine binds it (a Pragmatic <c>[Entity]</c> declaring its
///     members). Around it on both: the statements, the tenant's filter, the DTO and the list query, and with Actions the set action, the
///     recompute job where Pragmatic.Jobs runs it, and the permissions.
/// </summary>
internal static class DisplayNameArtifacts
{
    /// <summary>The files where an engine persists the table; the same files go to the engine's binding.</summary>
    public static IEnumerable<Artifact> ForEngine(DisplayNameBoundaryModel boundary, bool withActions, bool queues, bool snakeCase)
    {
        var table = boundary.Table;
        var columns = DisplayNamePatternColumns.Columns().AsImmutableArray();
        if (boundary.TenantScoped)
            columns = columns.Insert(0, DisplayNamePatternColumns.Tenant);
        yield return new TraitEngineEntityTemplate(new TraitEngineEntityModel(table.Namespace, table.TypeName, Parent: null, IsSoftDelete: false,
            ConcurrencyAware: false, columns, EquatableArray<string>.Empty, EquatableArray<TraitEngineReferenceModel>.Empty, "[HasDisplayName]",
            EquatableArray<string>.Empty)
        {
            IsTenantScoped = boundary.TenantScoped,
            BelongsTo = table.BoundaryFullTypeName,
        }).RenderOutput();
        foreach (var artifact in AroundTheTable(boundary, withActions, queues, snakeCase, declaresItsSort: true))
            yield return artifact;
    }

    /// <summary>The files where EF Core persists the table.</summary>
    public static IEnumerable<Artifact> ForEfCore(DisplayNameBoundaryModel boundary, bool withActions, bool queues, bool snakeCase, EfCoreProvider provider)
    {
        var table = boundary.Table;
        yield return new DisplayNamePatternEntityTemplate(table).RenderOutput();
        yield return new DisplayNamePatternConfigTemplate(table).RenderOutput();
        yield return TraitRepositories.Repository(table.TypeName, table.Namespace, table.BoundaryFullTypeName, table.BoundaryName,
            isSoftDelete: false, provider, table.Trigger, key: "PersistenceId");
        foreach (var artifact in AroundTheTable(boundary, withActions, queues, snakeCase, declaresItsSort: false))
            yield return artifact;
    }

    private static IEnumerable<Artifact> AroundTheTable(DisplayNameBoundaryModel boundary, bool withActions, bool queues, bool snakeCase, bool declaresItsSort)
    {
        var table = boundary.Table;
        foreach (var filter in EntityShapeArtifacts.Filters(DisplayNameModels.Shape(table, boundary.TenantScoped)))
            yield return filter;
        yield return new DisplayNameStatementsTemplate(boundary, snakeCase).RenderOutput();
        yield return new DisplayNamePatternDtoTemplate(table).RenderOutput();
        yield return new DisplayNamePatternListQueryTemplate(table, declaresItsSort).RenderOutput();
        if (!withActions)
            yield break;

        yield return new DisplayNamePatternActionTemplate(table, queues).RenderOutput();
        if (queues)
            yield return new DisplayNameRecomputeJobTemplate(table).RenderOutput();
        yield return new DisplayNamePermissionsTemplate(table).RenderOutput();
    }
}
