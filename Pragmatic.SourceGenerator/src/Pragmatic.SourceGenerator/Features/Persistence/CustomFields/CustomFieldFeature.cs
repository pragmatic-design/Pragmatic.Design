using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Manifest.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Models;
using Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields;

/// <summary>
///     The definitions tables of <c>[HasCustomFields]</c>: one per boundary whose entities declare it, with the source every engine's save reads
///     to judge the values (#1135). Its outputs join the traits' (<see cref="TraitFeature" />), which hand the same kinds of models to the same
///     features. The documents engine does not judge custom field values and refuses the attribute (PRAG3115): nothing is generated for it.
/// </summary>
internal static class CustomFieldFeature
{
    /// <summary>The outputs the other features build the tables' plumbing from.</summary>
    internal sealed record Outputs(
        IncrementalValueProvider<ImmutableArray<TraitEntityInfo>> Entities,
        IncrementalValueProvider<ImmutableArray<ActionModel>> Actions,
        IncrementalValueProvider<ImmutableArray<QueryModel>> Queries,
        IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints,
        IncrementalValueProvider<ImmutableArray<ManifestTypeModel>> ManifestTypes,
        IncrementalValueProvider<EquatableArray<ShapeSourceModel>> EngineSources,
        IncrementalValueProvider<ImmutableArray<string>> Permissions);

    /// <param name="context">The generator's context.</param>
    /// <param name="features">What the compilation references: the engine the tables are generated for.</param>
    /// <param name="optionTables">The option tables (<c>[TenantOptions]</c>), where a choice's option set is looked up.</param>
    public static Outputs Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features,
        IncrementalValueProvider<ImmutableArray<TraitEntityInfo>> optionTables)
    {
        var entities = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.HasCustomFields,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: CustomFieldReader.Transform);

        // One table per boundary, with the option table of the same boundary when it has one.
        var boundaries = entities.Collect().Combine(optionTables).Select(static (pair, _) => pair.Left
            .GroupBy(static e => e.Table)
            .Select(g => new CustomFieldBoundaryModel(
                g.Key,
                g.Any(static e => e.IsTenantScoped),
                g.Select(static e => e.FullTypeName).Distinct().OrderBy(static n => n, StringComparer.Ordinal).ToEquatableArray(),
                OptionTableOf(g.Key, pair.Right)))
            .OrderBy(static b => b.Table.FullTypeName, StringComparer.Ordinal)
            .ToImmutableArray())
            .WithComparer(ImmutableArraySequenceComparer<CustomFieldBoundaryModel>.Instance);

        var withFeatures = boundaries.Combine(features);
        var rootNamespace = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Global");
        context.RegisterSourceOutputSafe(withFeatures.Combine(rootNamespace), static (ctx, input) =>
        {
            var ((all, detected), rootNs) = input;
            if (all.IsDefaultOrEmpty || !Generates(detected))
                return;

            var engine = TraitEngineChildren.Apply(detected);
            foreach (var boundary in all)
            {
                var artifacts = engine
                    ? CustomFieldArtifacts.ForEngine(boundary, detected.HasActions)
                    : CustomFieldArtifacts.ForEfCore(boundary, detected.HasActions, detected.EfCoreProvider);
                foreach (var artifact in artifacts)
                    if (!artifact.IsEmpty) ctx.AddSource(artifact);
            }

            var metadata = new TraitEntityMetadataTemplate(all.Select(static b => CustomFieldModels.EntityInfo(b.Table, b.TenantScoped)).ToImmutableArray(),
                rootNs, "CustomFieldEntities", TraitFeature.EfCoreRepositories(detected)).RenderOutput();
            if (!metadata.IsEmpty)
                ctx.AddSource(metadata);
        });

        // What a compilation that generates no table hands on: nothing, so no feature builds plumbing for a class that is not there.
        var generated = withFeatures.Select(static (pair, _) => Generates(pair.Right) ? pair.Left : ImmutableArray<CustomFieldBoundaryModel>.Empty);
        var generatedWithFeatures = generated.Combine(features);
        return new Outputs(
            Entities: generated.Select(static (all, _) => all.Select(static b => CustomFieldModels.EntityInfo(b.Table, b.TenantScoped)).ToImmutableArray()),
            Actions: generatedWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static b => CustomFieldOperationModels.Actions(b.Table)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Queries: generatedWithFeatures.Select(static (pair, _) =>
                pair.Left.Select(b => CustomFieldOperationModels.ListQuery(b.Table, TraitEngineChildren.Apply(pair.Right))).ToImmutableArray()),
            Endpoints: generatedWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static b => CustomFieldOperationModels.Endpoints(b.Table)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            ManifestTypes: generated.Select(static (all, _) => all.Select(static b => TraitManifestTypeBuilder.Dto(
                $"global::{b.Table.Namespace}.{b.Table.DtoTypeName}", b.Table.DtoTypeName, b.Table.BoundaryName, CustomFieldDtoShape.Properties())).ToImmutableArray()),
            EngineSources: withFeatures.Select(static (pair, _) => Sources(pair.Left, pair.Right)),
            Permissions: generated.Select(static (all, _) => all.SelectMany(static b => new[] { b.Table.ReadPermission, b.Table.ManagePermission }).ToImmutableArray()));
    }

    /// <summary>EF Core, or the Sql engine: the documents engine refuses <c>[HasCustomFields]</c>.</summary>
    private static bool Generates(DetectedFeatures features)
        => features.HasPersistenceEFCore || (TraitEngineChildren.Apply(features) && features.HasPersistenceSql);

    /// <summary>The option table beside the definitions table: the same boundary, so the same namespace and name.</summary>
    private static string? OptionTableOf(CustomFieldTableModel table, ImmutableArray<TraitEntityInfo> optionTables)
    {
        foreach (var options in optionTables)
        {
            if (options.Namespace == table.Namespace && options.BoundaryName == table.BoundaryName)
                return string.IsNullOrEmpty(options.Namespace) ? options.TypeName : $"{options.Namespace}.{options.TypeName}";
        }

        return null;
    }

    /// <summary>The tables' files as the Sql engine binds them; empty when EF Core persists them.</summary>
    private static EquatableArray<ShapeSourceModel> Sources(ImmutableArray<CustomFieldBoundaryModel> boundaries, DetectedFeatures features)
    {
        if (!TraitEngineChildren.Apply(features) || !Generates(features))
            return EquatableArray<ShapeSourceModel>.Empty;
        return boundaries
            .SelectMany(b => CustomFieldArtifacts.ForEngine(b, features.HasActions))
            .Where(static a => !a.IsEmpty)
            .Select(static a => new ShapeSourceModel(a.HintName, a.Text))
            .ToEquatableArray();
    }
}
