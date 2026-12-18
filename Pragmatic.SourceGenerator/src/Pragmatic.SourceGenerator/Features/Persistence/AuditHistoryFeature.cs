using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>The check on <c>[AuditHistory]</c>'s declarations (#1137): a member the history records nothing of (PRAG0758).</summary>
/// <remarks>Read off the attribute rather than the entity model, as <see cref="AssociationFeature" /> is: the model carries what is recorded, not what is not.</remarks>
internal static class AuditHistoryFeature
{
    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        var problems = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.AuditHistory,
                predicate: static (node, _) => node is PropertyDeclarationSyntax,
                transform: static (ctx, _) => Problem(ctx))
            .Where(static p => p is not null)
            .Select(static (p, _) => p!);

        context.RegisterSourceOutputSafe(problems, static (ctx, p) =>
            ctx.ReportDiagnostic(Diagnostic.Create(AuditHistoryDiagnostics.NothingRecorded, p.Where?.ToLocation(), [.. p.Arguments])));
    }

    private static AuditHistoryProblem? Problem(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not IPropertySymbol { ContainingType: { } type } property)
            return null;

        var reason = !IsAudited(type)
            ? $"'{type.Name}' is not [Audited], so nothing about it is recorded"
            : !AuditHistoryReader.IsRecorded(property) && AuditHistoryReader.Declared(property).Value != AuditHistoryReader.Omitted
                ? "the history records members with a setter that hold one value (a primitive, a string, an enum, a Guid, a date or a time), " +
                  "and not a navigation, a collection or a value object"
                : null;
        if (reason is null)
            return null;

        var where = LocationInfo.From(ctx.Attributes[0].ApplicationSyntaxReference?.GetSyntax().GetLocation());
        return new AuditHistoryProblem(where, [type.Name, property.Name, reason]);
    }

    private static bool IsAudited(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(static a => a.AttributeClass?.ToDisplayString() == AttributeNames.Audited))
                return true;
        }

        return false;
    }
}
