using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Pragmatic.Persistence.DisplayNames;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Diagnostics;
using Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>Reads a <c>[HasDisplayName]</c> entity: the map its statements are written from, and what is wrong with its declaration.</summary>
internal static class DisplayNameReader
{
    public static DisplayNameEntityModel Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        var entity = (INamedTypeSymbol)context.TargetSymbol;
        var where = LocationInfo.From(DisplayNameAttributes.Where(entity, AttributeNames.HasDisplayName));
        var problems = new List<DisplayNameProblem>();
        var tokens = DisplayNameTokens.Of(entity);
        var hasCustomFields = TraitPropertyResolver.HasCustomFields(entity);

        string? defaultParts = null;
        if (DisplayNameAttributes.Pattern(entity) is { } pattern)
        {
            if (!DisplayNamePatterns.TryParse(pattern, out var parts, out var problem))
                problems.Add(new DisplayNameProblem(DisplayNameDiagnostics.UnknownToken.Id, entity.Name, problem!, where));
            else
            {
                var known = new HashSet<string>(tokens.Select(static t => t.Name), StringComparer.Ordinal);
                foreach (var token in DisplayNamePatterns.UnknownTokens(parts, known))
                {
                    if (hasCustomFields && token.StartsWith("CustomFields.", StringComparison.Ordinal))
                        continue;
                    var id = TooDeep(entity, token) ? DisplayNameDiagnostics.TokenTooDeep.Id : DisplayNameDiagnostics.UnknownToken.Id;
                    problems.Add(new DisplayNameProblem(id, entity.Name, token, where));
                }

                defaultParts = DisplayNamePatterns.ToJson(parts);
            }
        }

        DisplayNameColumn? category = null;
        if (DisplayNameAttributes.ClassifiedBy(entity) is { } classifiedBy)
        {
            if (HasMember(entity, classifiedBy))
                category = DisplayNameTokens.Column(entity, classifiedBy);
            else
                problems.Add(new DisplayNameProblem(DisplayNameDiagnostics.UnknownClassifier.Id, entity.Name, classifiedBy,
                    LocationInfo.From(DisplayNameAttributes.Where(entity, AttributeNames.ClassifiedBy)) ?? where));
        }

        var tenantScoped = TraitDetector.Detect(entity).IsMultiTenant;
        var table = TenantOptionReader.TableOf(entity);
        return new DisplayNameEntityModel(
            entity.ToDisplayString(),
            entity.Name,
            tenantScoped,
            DisplayNameTokens.Table(entity),
            DisplayNameTokens.Column(entity, "Id"),
            DisplayNameTokens.Column(entity, TraitPropertyResolver.DisplayNameMember),
            tenantScoped ? DisplayNameTokens.Column(entity, "TenantId") : null,
            category,
            hasCustomFields ? DisplayNameTokens.Column(entity, TraitPropertyResolver.CustomFieldsMember) : null,
            defaultParts,
            tokens.ToEquatableArray(),
            new DisplayNameTableModel(table.Namespace, table.BoundaryName, table.BoundaryFullTypeName),
            problems.ToEquatableArray());
    }

    /// <summary>
    ///     A token that walks past a direct relation: three segments or more, or a relation's member that is itself a relation
    ///     (<c>@Category.Parent</c>, a grandparent).
    /// </summary>
    private static bool TooDeep(INamedTypeSymbol entity, string token)
    {
        var segments = token.Split('.');
        if (segments.Length >= 3)
            return true;
        if (segments.Length != 2)
            return false;
        foreach (var relation in TraitPropertyResolver.GetDisplayNameRelations(entity))
        {
            if (relation.Navigation == segments[0])
                return DisplayNameTokens.Navigations(relation.Target).Contains(segments[1]);
        }

        return false;
    }

    /// <summary>A member the record has: declared, or a foreign key a relation generates (<c>CategoryId</c>).</summary>
    private static bool HasMember(INamedTypeSymbol entity, string name)
    {
        for (INamedTypeSymbol? current = entity; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(name).OfType<IPropertySymbol>().Any())
                return true;
        }

        return TraitPropertyResolver.GetRelationForeignKeys(entity).Any(k => k.Name == name)
               || TraitPropertyResolver.GetParentForeignKeys(entity).Any(k => k.Name == name);
    }
}
