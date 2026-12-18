using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using Pragmatic.SourceGenerator.Features.Manifest.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames;

/// <summary>
///     The display names of <c>[HasDisplayName]</c> (#1136): per boundary, the statements that compose each entity's name in the database, the
///     pattern table its tenants write, and the job that recomputes the names after a pattern changes. Its outputs join the custom fields' and the
///     traits' (<see cref="TraitFeature" />). The documents engine refuses the attribute (PRAG3116): nothing is generated for it.
/// </summary>
internal static class DisplayNameFeature
{
    /// <summary>The outputs the other features build the table's plumbing from.</summary>
    internal sealed record Outputs(
        IncrementalValueProvider<ImmutableArray<TraitEntityInfo>> Entities,
        IncrementalValueProvider<ImmutableArray<ActionModel>> Actions,
        IncrementalValueProvider<ImmutableArray<QueryModel>> Queries,
        IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints,
        IncrementalValueProvider<ImmutableArray<ManifestTypeModel>> ManifestTypes,
        IncrementalValueProvider<EquatableArray<ShapeSourceModel>> EngineSources,
        IncrementalValueProvider<ImmutableArray<string>> Permissions,
        IncrementalValueProvider<ImmutableArray<JobModel>> Jobs);

    public static Outputs Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features)
    {
        var entities = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.HasDisplayName,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: DisplayNameReader.Transform);

        context.RegisterSourceOutputSafe(entities.Combine(context.CompilationProvider), static (ctx, input) =>
        {
            foreach (var problem in input.Left.Problems)
                ctx.ReportDiagnostic(Diagnostic.Create(DisplayNameDiagnostics.ById(problem.Id), problem.Where?.ToLocation(input.Right) ?? Location.None,
                    problem.Subject, problem.Detail));
        });

        // One table per boundary; an entity with a problem is left out, its diagnostic says why.
        var boundaries = entities.Collect().Select(static (all, _) => all
                .Where(static e => e.Problems.Count == 0)
                .GroupBy(static e => e.PatternTable)
                .Select(g => new DisplayNameBoundaryModel(
                    g.Key,
                    g.Any(static e => e.IsTenantScoped),
                    g.OrderBy(static e => e.FullTypeName, StringComparer.Ordinal).ToEquatableArray()))
                .OrderBy(static b => b.Table.FullTypeName, StringComparer.Ordinal)
                .ToImmutableArray())
            .WithComparer(ImmutableArraySequenceComparer<DisplayNameBoundaryModel>.Instance);

        var withFeatures = boundaries.Combine(features);
        var rootNamespace = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Global");
        context.RegisterSourceOutputSafe(withFeatures.Combine(rootNamespace), static (ctx, input) =>
        {
            var ((all, detected), rootNs) = input;
            if (all.IsDefaultOrEmpty || !Generates(detected))
                return;

            foreach (var boundary in all)
                foreach (var artifact in ArtifactsOf(boundary, detected))
                    if (!artifact.IsEmpty) ctx.AddSource(artifact);

            var metadata = new TraitEntityMetadataTemplate(all.Select(static b => DisplayNameModels.EntityInfo(b.Table, b.TenantScoped)).ToImmutableArray(),
                rootNs, "DisplayNamePatternEntities", TraitFeature.EfCoreRepositories(detected)).RenderOutput();
            if (!metadata.IsEmpty)
                ctx.AddSource(metadata);
        });

        // What a compilation that generates no table hands on: nothing, so no feature builds plumbing for a class that is not there.
        var generated = withFeatures.Select(static (pair, _) => Generates(pair.Right) ? pair.Left : ImmutableArray<DisplayNameBoundaryModel>.Empty);
        var generatedWithFeatures = generated.Combine(features);
        return new Outputs(
            Entities: generated.Select(static (all, _) => all.Select(static b => DisplayNameModels.EntityInfo(b.Table, b.TenantScoped)).ToImmutableArray()),
            Actions: generatedWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(b => DisplayNameOperationModels.Actions(b.Table, pair.Right.HasJobs)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Queries: generatedWithFeatures.Select(static (pair, _) =>
                pair.Left.Select(b => DisplayNameOperationModels.ListQuery(b.Table, TraitEngineChildren.Apply(pair.Right))).ToImmutableArray()),
            Endpoints: generatedWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static b => DisplayNameOperationModels.Endpoints(b.Table)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            ManifestTypes: generated.Select(static (all, _) => all.Select(static b => TraitManifestTypeBuilder.Dto(
                $"global::{b.Table.Namespace}.{b.Table.DtoTypeName}", b.Table.DtoTypeName, b.Table.BoundaryName, DisplayNamePatternDtoShape.Properties())).ToImmutableArray()),
            EngineSources: withFeatures.Select(static (pair, _) => Sources(pair.Left, pair.Right)),
            Permissions: generated.Select(static (all, _) => all.SelectMany(static b => new[] { b.Table.ReadPermission, b.Table.ManagePermission }).ToImmutableArray()),
            Jobs: generatedWithFeatures.Select(static (pair, _) => pair.Right is { HasActions: true, HasJobs: true }
                ? pair.Left.Select(static b => DisplayNameOperationModels.Job(b.Table)).ToImmutableArray()
                : ImmutableArray<JobModel>.Empty));
    }

    /// <summary>EF Core, or the Sql engine: the documents engine refuses <c>[HasDisplayName]</c>.</summary>
    private static bool Generates(DetectedFeatures features)
        => features.HasPersistenceEFCore || (TraitEngineChildren.Apply(features) && features.HasPersistenceSql);

    private static IEnumerable<Artifact> ArtifactsOf(DisplayNameBoundaryModel boundary, DetectedFeatures detected)
        => TraitEngineChildren.Apply(detected)
            ? DisplayNameArtifacts.ForEngine(boundary, detected.HasActions, detected.HasJobs, detected.SnakeCaseNames)
            : DisplayNameArtifacts.ForEfCore(boundary, detected.HasActions, detected.HasJobs, detected.SnakeCaseNames, detected.EfCoreProvider);

    /// <summary>The table's files as the Sql engine binds them; empty when EF Core persists them.</summary>
    private static EquatableArray<ShapeSourceModel> Sources(ImmutableArray<DisplayNameBoundaryModel> boundaries, DetectedFeatures features)
    {
        if (!TraitEngineChildren.Apply(features) || !Generates(features))
            return EquatableArray<ShapeSourceModel>.Empty;
        return boundaries
            .SelectMany(b => ArtifactsOf(b, features))
            .Where(static a => !a.IsEmpty)
            .Select(static a => new ShapeSourceModel(a.HintName, a.Text))
            .ToEquatableArray();
    }
}
