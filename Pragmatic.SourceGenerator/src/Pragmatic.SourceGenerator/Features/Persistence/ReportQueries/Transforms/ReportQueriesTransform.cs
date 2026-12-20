using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.ReportQueries.Transforms;

/// <summary>Reads <c>[EnableReportQueries]</c> on a boundary class.</summary>
internal static class ReportQueriesTransform
{
    public static ReportQueriesBoundaryModel Boundary(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        // [EnableReportQueries] targets classes only, and the pipeline calls this for a type that carries it: a failing cast is a broken invariant.
        var boundary = (INamedTypeSymbol)context.TargetSymbol;
        var shortName = BoundaryOwnershipReader.StripBoundarySuffix(boundary.Name);
        var compilation = context.SemanticModel.Compilation;
        return new ReportQueriesBoundaryModel
        {
            Namespace = boundary.ContainingNamespace.IsGlobalNamespace ? "" : boundary.ContainingNamespace.ToDisplayString(),
            BoundaryFullTypeName = boundary.ToDisplayString(),
            BoundaryShortName = shortName,
            Slug = shortName.ToLowerInvariant(),
            IsOnBoundary = boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.Boundary),
            // The engines' registration of the store is in the module, beside the boundary's session; EF Core's is the host's, which has it.
            EngineStoreMissing = (compilation.GetTypeByMetadataName("Pragmatic.Persistence.Sql.SqlSession") is not null
                                  || compilation.GetTypeByMetadataName("Pragmatic.Persistence.Documents.DocSession") is not null)
                                 && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineReportQueries) is null,
            LocationInfo = LocationInfo.From(boundary.Locations.Length > 0 ? boundary.Locations[0] : null),
        };
    }
}
