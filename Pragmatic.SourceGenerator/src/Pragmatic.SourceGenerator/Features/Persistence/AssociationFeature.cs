using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.Models;
using Pragmatic.SourceGenerator.Features.Persistence.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence;

/// <summary>
///     The checks on <c>[Associates&lt;TParent, TChild&gt;]</c>'s declarations (#1140): a side that is not an entity (PRAG0755), two linked types
///     stored under one name (PRAG0756), more than one role (PRAG0757).
/// </summary>
/// <remarks>Read off the attribute rather than the entity model, as <see cref="FreezableFeature" /> is: the model carries what is generated, not what is wrong.</remarks>
internal static class AssociationFeature
{
    private const string EntityAttributeNamespace = "Pragmatic.Persistence.Entity";

    public static void Register(IncrementalGeneratorInitializationContext context)
    {
        var problems = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeNames.Associates,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: static (ctx, _) => Problems(ctx))
            .Where(static p => p.Count > 0);

        context.RegisterSourceOutputSafe(problems, static (ctx, all) =>
        {
            foreach (var p in all)
                ctx.ReportDiagnostic(Diagnostic.Create(ById(p.Id), p.Where?.ToLocation(), [.. p.Arguments]));
        });
    }

    private static DiagnosticDescriptor ById(string id) => id switch
    {
        "PRAG0755" => AssociationDiagnostics.NotAnEntity,
        "PRAG0756" => AssociationDiagnostics.SideNameCollides,
        _ => AssociationDiagnostics.RoleDeclaredTwice,
    };

    private static EquatableArray<AssociationProblem> Problems(GeneratorAttributeSyntaxContext ctx)
    {
        if (ctx.TargetSymbol is not INamedTypeSymbol type)
            return EquatableArray<AssociationProblem>.Empty;

        var problems = ImmutableArray.CreateBuilder<AssociationProblem>();
        var where = LocationInfo.From(ctx.Attributes[0].ApplicationSyntaxReference?.GetSyntax().GetLocation());
        if (!IsEntity(type))
            problems.Add(new AssociationProblem(AssociationDiagnostics.NotAnEntity.Id, where, [type.Name, type.Name]));

        var byName = new Dictionary<string, INamedTypeSymbol>(StringComparer.Ordinal);
        var reported = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (attribute, parent, child) in AssociationReader.Declarations(type))
        {
            var at = LocationInfo.From(attribute.ApplicationSyntaxReference?.GetSyntax().GetLocation()) ?? where;
            foreach (var side in new[] { parent, child })
            {
                if (!IsEntity(side) && reported.Add("entity:" + side.ToDisplayString()))
                    problems.Add(new AssociationProblem(AssociationDiagnostics.NotAnEntity.Id, at, [type.Name, side.ToDisplayString()]));

                if (byName.TryGetValue(side.Name, out var other))
                {
                    if (!SymbolEqualityComparer.Default.Equals(other, side) && reported.Add("name:" + side.Name))
                        problems.Add(new AssociationProblem(AssociationDiagnostics.SideNameCollides.Id, at,
                            [type.Name, other.ToDisplayString(), side.ToDisplayString(), side.Name]));
                }
                else
                {
                    byName[side.Name] = side;
                }
            }
        }

        var roles = AssociationReader.RoleMembers(type).Select(static p => p.Name).ToList();
        if (roles.Count > 1)
            problems.Add(new AssociationProblem(AssociationDiagnostics.RoleDeclaredTwice.Id, where, [type.Name, string.Join("', '", roles)]));

        return problems.ToImmutable();
    }

    /// <summary>Whether <paramref name="type" />, or a type it derives from, carries <c>[Entity]</c> in either form.</summary>
    private static bool IsEntity(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetAttributes().Any(static a => a.AttributeClass is { OriginalDefinition.Name: "EntityAttribute" } attribute
                                                         && attribute.ContainingNamespace?.ToDisplayString() == EntityAttributeNamespace))
                return true;
        }

        return false;
    }
}
