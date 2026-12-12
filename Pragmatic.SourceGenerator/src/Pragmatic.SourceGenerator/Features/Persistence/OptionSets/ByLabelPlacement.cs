using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

/// <summary>
///     Where <c>ByLabel</c> is honoured: on a <c>[Query]</c>, whose generators compute the label (#1134). The other readers of <c>[Filter]</c> and
///     <c>[Sort]</c> do not, and a <c>ByLabel</c> there is refused (PRAG0655) instead of comparing the caller's text with the stored key.
/// </summary>
internal static class ByLabelPlacement
{
    private const string FilterAttribute = "Pragmatic.Persistence.Query.Attributes.FilterAttribute";
    private const string SortAttribute = "Pragmatic.Persistence.Query.Attributes.SortAttribute";

    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        Register(context, FilterAttribute, "Filter");
        Register(context, SortAttribute, "Sort");
    }

    private static void Register(IncrementalGeneratorInitializationContext context, string attribute, string name)
    {
        var problems = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                attribute,
                predicate: static (node, _) => node is PropertyDeclarationSyntax,
                transform: (ctx, _) => ctx.TargetSymbol is IPropertySymbol property
                                       && ctx.Attributes.Any(static a => a.NamedArguments.Any(static n => n is { Key: "ByLabel", Value.Value: true }))
                                       && !IsQuery(property.ContainingType)
                    ? new ByLabelOutsideAQuery(name, property.ContainingType.Name, property.Name, LocationInfo.From(property.Locations.FirstOrDefault()))
                    : null)
            .Where(static problem => problem is not null)
            .Select(static (problem, _) => problem!);

        context.RegisterSourceOutputSafe(problems, static (ctx, problem) =>
            ctx.ReportDiagnostic(Diagnostic.Create(OptionSetDiagnostics.ByLabelOutsideAQuery, problem.Location?.ToLocation(), problem.Attribute, problem.TypeName,
                problem.PropertyName)));
    }

    private static bool IsQuery(INamedTypeSymbol type)
        => type.GetAttributes().Any(static a => a.AttributeClass is { Name: "QueryAttribute" } query
                                                 && query.ContainingNamespace?.ToDisplayString() == "Pragmatic.Persistence.Query.Attributes");
}
