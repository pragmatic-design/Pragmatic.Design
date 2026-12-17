using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     The checks on <c>[Freezable]</c>'s declarations that no entity model carries: a member marked <c>[EditableWhenFrozen]</c> on a type
///     that cannot be frozen (PRAG0691).
/// </summary>
/// <remarks>
///     Read off the attribute rather than the entity: the type that carries a misplaced attribute is, by definition, often not an entity
///     the persistence transform would have read.
/// </remarks>
internal static class FreezableFeature
{
    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        var misplaced = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.EditableWhenFrozen,
                predicate: static (node, _) => node is PropertyDeclarationSyntax,
                transform: static (ctx, _) => Misplaced(ctx))
            .Where(static m => m is not null)
            .Select(static (m, _) => m!.Value);

        context.RegisterSourceOutputSafe(misplaced, static (ctx, m) => ctx.ReportDiagnostic(Diagnostic.Create(
            PersistenceDiagnostics.EditableWhenFrozenWithoutFreezable, m.Location?.ToLocation(), m.Member, m.Type)));
    }

    private static (string Member, string Type, LocationInfo? Location)? Misplaced(GeneratorAttributeSyntaxContext ctx)
    {
        // The rule is the freezable type's, and reads the members it and its base types declare: one declared on a type deriving from it is
        // not read, so it is reported too.
        if (ctx.TargetSymbol is not IPropertySymbol { ContainingType: { } type } property || FreezableReader.IsFreezable(type))
            return null;

        return (property.Name, type.Name, LocationInfo.From(ctx.Attributes[0].ApplicationSyntaxReference?.GetSyntax().GetLocation()));
    }
}
