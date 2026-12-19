using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Actions.Models;
using Pragmatic.SourceGenerator.Features.Endpoints.Models;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Templates;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData;

/// <summary>
///     The users' profile data (#1144): the operations of each <c>[EnableUserData]</c> boundary, and the kinds its assembly declares with
///     <c>[UserData("kind")]</c>. The table is mapped and registered by persistence (<c>DbContextFeature</c>, the engines' registration); what is
///     written here are actions and routes, handed to the features that wire them, as the recycle bin's are.
/// </summary>
internal static class UserDataFeature
{
    /// <summary>What the features that wire actions, routes and the permission catalogue are handed.</summary>
    internal sealed record Outputs(
        IncrementalValueProvider<ImmutableArray<ActionModel>> Actions,
        IncrementalValueProvider<ImmutableArray<EndpointModel>> Endpoints,
        IncrementalValueProvider<EquatableArray<string>> Permissions);

    public static Outputs Register(IncrementalGeneratorInitializationContext context, IncrementalValueProvider<DetectedFeatures> features)
    {
        var boundaries = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.EnableUserData,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: UserDataTransform.Boundary);

        context.RegisterSourceOutputSafe(boundaries.Combine(features), static (ctx, pair) =>
        {
            var (model, detected) = pair;
            Report(ctx, model);
            if (!detected.HasActions || !model.IsOnBoundary)
                return;
            foreach (var operation in UserDataOperationModels.AllOperations)
            {
                var artifact = new UserDataActionTemplate(model, operation).RenderOutput();
                if (!artifact.IsEmpty)
                    ctx.AddSource(artifact);
            }
        });

        var kinds = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.UserData,
                predicate: static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax or StructDeclarationSyntax,
                transform: UserDataTransform.Kind)
            .Collect()
            .Select(static (all, _) => all.OrderBy(static k => k.FullyQualifiedName, StringComparer.Ordinal).ToEquatableArray());
        var rootNamespace = context.CompilationProvider.Select(static (c, _) => c.AssemblyName ?? "Global");
        context.RegisterSourceOutputSafe(kinds.Combine(rootNamespace), static (ctx, pair) =>
        {
            var artifact = new UserDataKindsTemplate(pair.Right, pair.Left).RenderOutput();
            if (!artifact.IsEmpty)
                ctx.AddSource(artifact);
        });

        var all = boundaries.Collect().Combine(features);
        return new Outputs(
            Actions: all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.SelectMany(static m => UserDataOperationModels.Actions(m)).ToImmutableArray()
                : ImmutableArray<ActionModel>.Empty),
            Endpoints: all.Select(static (pair, _) => pair.Right.HasActions && pair.Right.HasEndpoints
                ? pair.Left.SelectMany(static m => UserDataOperationModels.Endpoints(m)).ToImmutableArray()
                : ImmutableArray<EndpointModel>.Empty),
            Permissions: all.Select(static (pair, _) => pair.Right.HasActions
                ? pair.Left.Where(static m => m.IsOnBoundary).Select(static m => m.SharePermission).Distinct(StringComparer.Ordinal)
                    .OrderBy(static p => p, StringComparer.Ordinal).ToEquatableArray()
                : EquatableArray<string>.Empty));
    }

    private static void Report(SourceProductionContext ctx, UserDataBoundaryModel model)
    {
        var location = model.LocationInfo?.ToLocation();
        if (!model.IsOnBoundary)
            ctx.ReportDiagnostic(UserDataDiagnostics.CannotApply, location, model.BoundaryFullTypeName,
                "the class is not a [Boundary], so there is no database to keep the documents in, and nothing is generated");
        else if (model.EngineStoreMissing)
            ctx.ReportDiagnostic(UserDataDiagnostics.CannotApply, location, model.BoundaryFullTypeName,
                "the module persists on the Sql or documents engine and does not reference Pragmatic.Persistence.UserData.Engines, so no store is " +
                "registered and every call fails");
    }
}
