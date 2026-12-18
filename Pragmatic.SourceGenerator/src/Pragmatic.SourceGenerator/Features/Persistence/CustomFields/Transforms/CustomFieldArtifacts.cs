using System.Collections.Generic;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Templates;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>
///     The files of a boundary's definitions table, for the engine that persists the boundary: EF Core's (the class on
///     <c>CustomFieldDefinitionBase</c>, its configuration and repository) or the Sql engine's (a Pragmatic <c>[Entity]</c> declaring its members,
///     which the engine also binds against). Around it on both: the tenant's filter, the source the saves read, the DTO and the list query, and
///     with Actions the operations that manage the definitions, the form, and their permissions.
/// </summary>
internal static class CustomFieldArtifacts
{
    /// <summary>The files where an engine persists the table; the same files go to the engine's binding.</summary>
    public static IEnumerable<Artifact> ForEngine(CustomFieldBoundaryModel boundary, bool withActions)
    {
        var table = boundary.Table;
        var columns = CustomFieldColumns.Columns().AsImmutableArray();
        if (boundary.TenantScoped)
            columns = columns.Insert(0, CustomFieldColumns.Tenant);
        EquatableArray<string> unique = ["EntityType", "FieldId"];
        yield return new TraitEngineEntityTemplate(new TraitEngineEntityModel(table.Namespace, table.TypeName, Parent: null, IsSoftDelete: false,
            ConcurrencyAware: false, columns, unique, EquatableArray<TraitEngineReferenceModel>.Empty, "[HasCustomFields]", EquatableArray<string>.Empty)
        {
            IsTenantScoped = boundary.TenantScoped,
            BelongsTo = table.BoundaryFullTypeName,
        }).RenderOutput();
        foreach (var artifact in AroundTheTable(boundary, withActions, declaresItsSort: true))
            yield return artifact;
    }

    /// <summary>The files where EF Core persists the table.</summary>
    public static IEnumerable<Artifact> ForEfCore(CustomFieldBoundaryModel boundary, bool withActions, EfCoreProvider provider)
    {
        var table = boundary.Table;
        yield return new CustomFieldDefinitionEntityTemplate(table).RenderOutput();
        yield return new CustomFieldDefinitionConfigTemplate(table).RenderOutput();
        yield return TraitRepositories.Repository(table.TypeName, table.Namespace, table.BoundaryFullTypeName, table.BoundaryName,
            isSoftDelete: false, provider, table.Trigger, key: "PersistenceId");
        foreach (var artifact in AroundTheTable(boundary, withActions, declaresItsSort: false))
            yield return artifact;
    }

    private static IEnumerable<Artifact> AroundTheTable(CustomFieldBoundaryModel boundary, bool withActions, bool declaresItsSort)
    {
        var table = boundary.Table;
        foreach (var filter in EntityShapeArtifacts.Filters(CustomFieldModels.Shape(table, boundary.TenantScoped)))
            yield return filter;
        yield return new CustomFieldSourceTemplate(boundary).RenderOutput();
        yield return new CustomFieldDtoTemplate(table).RenderOutput();
        yield return new CustomFieldListQueryTemplate(table, declaresItsSort).RenderOutput();
        if (!withActions)
            yield break;

        yield return new CustomFieldDefinitionActionTemplate(boundary, create: true).RenderOutput();
        yield return new CustomFieldDefinitionActionTemplate(boundary, create: false).RenderOutput();
        yield return new CustomFieldFormActionTemplate(table).RenderOutput();
        yield return new CustomFieldPermissionsTemplate(table).RenderOutput();
    }
}
