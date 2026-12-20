using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries;

/// <summary>
///     The report queries of each <c>[EnableReportQueries]</c> boundary (#1145): their operations, handed to the features that wire actions,
///     routes and permissions, as the profile data's are. The table is mapped and registered by persistence (<c>DbContextFeature</c>, the
///     engines' registration); the catalog of reportable members is <see cref="ReportCatalogFeature" />'s.
/// </summary>
internal static class ReportQueriesFeature
{
    /// <summary>What the features that wire actions, routes and the permission catalogue are handed.</summary>
    internal sealed record Outputs(
        IncrementalValueProvider<ImmutableArray<ActionModel>> Actions,
        IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints,
        IncrementalValueProvider<EquatableArray<string>> Permissions);

    public static Outputs Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features)
    {
        ReportCatalogFeature.Register(context, features);

        var boundaries = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.EnableReportQueries,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: ReportQueriesTransform.Boundary);

        context.RegisterSourceOutputSafe(boundaries.Combine(features), static (ctx, pair) =>
        {
            var (model, detected) = pair;
            Report(ctx, model);
            if (!detected.HasActions || !model.IsOnBoundary)
                return;
            foreach (var operation in ReportQueriesOperationModels.AllOperations)
            {
                var artifact = new ReportQueryActionTemplate(model, operation).RenderOutput();
                if (!artifact.IsEmpty)
                    ctx.AddSource(artifact);
            }
        });

        var all = boundaries.Collect().Combine(features);
        return new Outputs(
            Actions: all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static m => ReportQueriesOperationModels.Actions(m)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Endpoints: all.Select(static (pair, _) => pair.Right.HasActions && pair.Right.HasEndpoints
                ? pair.Left.SelectMany(static m => ReportQueriesOperationModels.Endpoints(m)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            Permissions: all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.Where(static m => m.IsOnBoundary)
                    .SelectMany(static m => new[] { m.EditPermission, m.PublishPermission, m.RunPermission })
                    .Distinct(StringComparer.Ordinal).OrderBy(static p => p, StringComparer.Ordinal).ToEquatableArray()
                : EquatableArray<string>.Empty));
    }

    private static void Report(SourceProductionContext ctx, ReportQueriesBoundaryModel model)
    {
        var location = model.LocationInfo?.ToLocation();
        if (!model.IsOnBoundary)
            ctx.ReportDiagnostic(ReportQueriesDiagnostics.CannotApply, location, model.BoundaryFullTypeName,
                "the class is not a [Boundary], so there is no database to keep the queries in, and nothing is generated");
        else if (model.EngineStoreMissing)
            ctx.ReportDiagnostic(ReportQueriesDiagnostics.CannotApply, location, model.BoundaryFullTypeName,
                "the module persists on the Sql or documents engine and does not reference Pragmatic.Persistence.ReportQueries.Engines, so no " +
                "store is registered and every call fails");
    }
}
