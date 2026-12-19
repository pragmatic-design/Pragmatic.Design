using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Sql.Transforms;
using Pragmatic.SourceGenerator.Features.Persistence.UserData.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.UserData.Transforms;

/// <summary>Reads <c>[EnableUserData]</c> on a boundary class, and <c>[UserData("kind")]</c> on a payload type.</summary>
internal static class UserDataTransform
{
    public static UserDataBoundaryModel Boundary(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        // [EnableUserData] targets classes only, and the pipeline calls this for a type that carries it: a failing cast is a broken invariant.
        var boundary = (INamedTypeSymbol)context.TargetSymbol;
        var shortName = BoundaryOwnershipReader.StripBoundarySuffix(boundary.Name);
        var compilation = context.SemanticModel.Compilation;
        return new UserDataBoundaryModel
        {
            Namespace = boundary.ContainingNamespace.IsGlobalNamespace ? "" : boundary.ContainingNamespace.ToDisplayString(),
            BoundaryFullTypeName = boundary.ToDisplayString(),
            BoundaryShortName = shortName,
            Slug = shortName.ToLowerInvariant(),
            IsOnBoundary = boundary.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.Boundary),
            // The engines' registration of the store is in the module, beside the boundary's session; EF Core's is the host's, which has it.
            EngineStoreMissing = (compilation.GetTypeByMetadataName("Pragmatic.Persistence.Sql.SqlSession") is not null
                                  || compilation.GetTypeByMetadataName("Pragmatic.Persistence.Documents.DocSession") is not null)
                                 && compilation.GetTypeByMetadataName(PragmaticRegistration.EngineUserData) is null,
            LocationInfo = LocationInfo.From(boundary.Locations.Length > 0 ? boundary.Locations[0] : null),
        };
    }

    public static UserDataKindModel Kind(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        var type = (INamedTypeSymbol)context.TargetSymbol;
        var arguments = context.Attributes[0].ConstructorArguments;
        var kind = arguments.Length == 1 && arguments[0].Value is string value ? value : "";
        return new UserDataKindModel(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), kind);
    }
}
