using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Manifest.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;
using Pragmatic.SourceGenerator.Features.Traits;
using Pragmatic.SourceGenerator.Features.Traits.Models;
using Pragmatic.SourceGenerator.Features.Traits.Templates;
using Pragmatic.SourceGenerator.Features.Traits.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

/// <summary>
///     The option tables a tenant edits: one per boundary whose entities mark a member <c>[TenantOptions]</c>, with what manages and checks it.
///     Its outputs join the traits' (<see cref="TraitFeature" />), which hand the same kinds of models to the same features.
/// </summary>
internal static class TenantOptionFeature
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

    /// <summary>A boundary's table and whether its rows belong to a tenant.</summary>
    private sealed record Table(TenantOptionTableModel Names, bool TenantScoped);

    public static Outputs Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features)
    {
        var members = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                TenantOptionReader.TenantOptionsAttribute,
                predicate: static (node, _) => node is PropertyDeclarationSyntax,
                transform: TenantOptionReader.Transform)
            .Where(static member => member is not null)
            .Select(static (member, _) => member!);

        context.RegisterSourceOutputSafe(members, static (ctx, member) =>
        {
            if (!member.IsString)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.TenantOptionsNotAString, member.Location?.ToLocation(),
                    member.EntityTypeName, member.PropertyName));
            if (!member.SetIsStorable)
                ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.TenantOptionsSetUnstorable, member.Location?.ToLocation(),
                    member.EntityTypeName, member.PropertyName, member.Set));
        });

        // One table per boundary, from the members a write can check: a member refused above declares nothing.
        var tables = members.Collect().Select(static (all, _) => all
            .Where(static m => m.IsString && m.SetIsStorable)
            .GroupBy(static m => m.Table)
            .Select(static g => new Table(g.Key, g.Any(static m => m.EntityIsTenantScoped)))
            .OrderBy(static t => t.Names.FullTypeName, StringComparer.Ordinal)
            .ToImmutableArray())
            .WithComparer(ImmutableArraySequenceComparer<Table>.Instance);

        var tablesWithFeatures = tables.Combine(features);
        var rootNamespace = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Global");
        context.RegisterSourceOutputSafe(tablesWithFeatures.Combine(rootNamespace), static (ctx, input) =>
        {
            var ((all, detected), rootNs) = input;
            var engine = TraitEngineChildren.Apply(detected);
            if (all.IsDefaultOrEmpty || (!engine && !detected.HasPersistenceEFCore))
                return;

            foreach (var table in all)
            {
                var artifacts = engine
                    ? TenantOptionArtifacts.ForEngine(table.Names, table.TenantScoped, detected.HasActions)
                    : TenantOptionArtifacts.ForEfCore(table.Names, table.TenantScoped, detected.HasActions, detected.EfCoreProvider);
                foreach (var artifact in artifacts)
                    if (!artifact.IsEmpty) ctx.AddSource(artifact);
            }

            var metadata = new TraitEntityMetadataTemplate(all.Select(static t => TenantOptionModels.EntityInfo(t.Names, t.TenantScoped)).ToImmutableArray(),
                rootNs, "TenantOptionEntities", TraitFeature.EfCoreRepositories(detected)).RenderOutput();
            if (!metadata.IsEmpty)
                ctx.AddSource(metadata);
        });

        return new Outputs(
            Entities: tables.Select(static (all, _) => all.Select(static t => TenantOptionModels.EntityInfo(t.Names, t.TenantScoped)).ToImmutableArray()),
            Actions: tablesWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static t => TenantOptionModels.Actions(t.Names)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Queries: tablesWithFeatures.Select(static (pair, _) =>
                pair.Left.Select(t => TenantOptionModels.ListQuery(t.Names, TraitEngineChildren.Apply(pair.Right))).ToImmutableArray()),
            Endpoints: tablesWithFeatures.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static t => TenantOptionModels.Endpoints(t.Names)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            ManifestTypes: tables.Select(static (all, _) => all.Select(static t => TraitManifestTypeBuilder.Dto(
                $"global::{t.Names.Namespace}.{t.Names.DtoTypeName}", t.Names.DtoTypeName, t.Names.BoundaryName, TenantOptionDtoShape.Properties())).ToImmutableArray()),
            EngineSources: tablesWithFeatures.Select(static (pair, _) => Sources(pair.Left, pair.Right)),
            Permissions: tables.Select(static (all, _) => all.SelectMany(static t => new[] { t.Names.ReadPermission, t.Names.ManagePermission }).ToImmutableArray()));
    }

    /// <summary>The tables' files as the engines bind them; empty when EF Core persists them.</summary>
    private static EquatableArray<ShapeSourceModel> Sources(ImmutableArray<Table> tables, DetectedFeatures features)
    {
        if (!TraitEngineChildren.Apply(features))
            return EquatableArray<ShapeSourceModel>.Empty;
        return tables
            .SelectMany(t => TenantOptionArtifacts.ForEngine(t.Names, t.TenantScoped, features.HasActions))
            .Where(static a => !a.IsEmpty)
            .Select(static a => new ShapeSourceModel(a.HintName, a.Text))
            .ToEquatableArray();
    }
}
