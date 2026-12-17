using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Jobs.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.RecycleBin.Models;
using Pragmatic.SourceGenerator.Features.RecycleBin.Templates;
using Pragmatic.SourceGenerator.Features.RecycleBin.Transforms;
using Pragmatic.SourceGenerator.Features.Resource.Diagnostics;
using Pragmatic.SourceGenerator.Features.Traits;

namespace Pragmatic.SourceGenerator.Features.RecycleBin;

/// <summary>
///     <c>[RecycleBin]</c> on a boundary: the list of its deleted rows, the restore from there, and the purge after the retention.
/// </summary>
/// <remarks>
///     What it writes are actions, routes and a job like any other, so it hands their models to the features that wire those, and the
///     files themselves to the engines that compile the reads in them.
/// </remarks>
internal static class RecycleBinFeature
{
    public static RecycleBinOutput Register(
        IncrementalGeneratorInitializationContext context,
        IncrementalValueProvider<DetectedFeatures> features)
    {
        var bins = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.RecycleBin,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: RecycleBinTransform.Transform)
            .Combine(features)
            .Select(static (pair, _) => pair.Left with { PurgeHasNoScheduler = !pair.Right.HasJobs });

        context.RegisterSourceOutputSafe(bins.Combine(features), static (ctx, pair) =>
        {
            var (model, detected) = pair;
            Report(ctx, model);
            if (!detected.HasActions)
                return;

            foreach (var artifact in Files(model))
                ctx.AddSource(artifact);
        });

        var all = bins.Collect().Combine(features);
        return new RecycleBinOutput
        {
            Actions = all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static m => RecycleBinModelBuilder.Actions(m)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Endpoints = all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static m => RecycleBinModelBuilder.Endpoints(m)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            Jobs = all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.Select(RecycleBinModelBuilder.PurgeJob).Where(static j => j is not null).Select(static j => j!).ToImmutableArray()
                : ImmutableArray<JobModel>.Empty),
            // The engines compile the Spec<T>.Where reads of these files where they see them, and they see only what they are handed.
            EngineSources = all.Select(static (pair, _) => pair.Right.HasActions && TraitEngineChildren.Apply(pair.Right)
                ? pair.Left.SelectMany(Files).Select(static a => new ShapeSourceModel(a.HintName, a.Text)).ToImmutableArray().ToEquatableArray()
                : EquatableArray<ShapeSourceModel>.Empty),
        };
    }

    private static IEnumerable<Artifact> Files(RecycleBinModel model)
    {
        Artifact[] artifacts =
        [
            new RecycleBinListActionTemplate(model).RenderOutput(),
            new RecycleBinRestoreActionTemplate(model).RenderOutput(),
            new RecycleBinPurgeJobTemplate(model).RenderOutput(),
        ];
        return artifacts.Where(static a => !a.IsEmpty);
    }

    private static void Report(SourceProductionContext ctx, RecycleBinModel model)
    {
        var location = model.LocationInfo?.ToLocation();
        if (!model.IsOnBoundary)
        {
            ctx.ReportDiagnostic(ResourceDiagnostics.RecycleBinCannotApply, location, model.BoundaryFullTypeName,
                "the class is not a [Boundary], so there is no set of entities to collect, and nothing is generated");
            return;
        }

        if (model.HasPurge && model.PurgeHasNoScheduler)
        {
            ctx.ReportDiagnostic(ResourceDiagnostics.RecycleBinCannotApply, location, model.BoundaryFullTypeName,
                $"RetentionDays = {model.RetentionDays} asks for a purge, and without Pragmatic.Jobs nothing runs it: deleted rows are kept forever");
        }

        foreach (var type in model.Types)
        {
            if (type.NotRestorableReason is { } reason)
                ctx.ReportDiagnostic(ResourceDiagnostics.RecycleBinTypeNotRestorable, location, model.BoundaryShortName, type.TypeName, reason);
        }
    }
}
