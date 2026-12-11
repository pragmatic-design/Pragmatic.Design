using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     Reads <c>[TenantOptions]</c>: for the feature that writes the boundary's option table, and for the mutation that checks a key a
///     write chooses. Both ask the same two questions here, so the table one writes is the table the other reads.
/// </summary>
internal static class TenantOptionReader
{
    /// <summary>The attribute's metadata name.</summary>
    public const string TenantOptionsAttribute = "Pragmatic.Persistence.OptionSets.TenantOptionsAttribute";

    /// <summary>The set a member's <c>[TenantOptions]</c> names, or null when the member has none.</summary>
    public static string? SetOf(IPropertySymbol property)
    {
        foreach (var attribute in property.GetAttributes())
        {
            if (attribute.AttributeClass?.ToDisplayString() == TenantOptionsAttribute)
                return attribute.ConstructorArguments.Length > 0 ? attribute.ConstructorArguments[0].Value as string ?? "" : "";
        }

        return null;
    }

    /// <summary>The option table of the entity's boundary: beside the boundary's class, or beside the entity without a boundary.</summary>
    public static TenantOptionTableModel TableOf(INamedTypeSymbol entity)
    {
        var (boundaryFullTypeName, boundaryName) = BoundaryOwnershipReader.BoundaryOf(entity);
        var ns = BoundaryOwnershipReader.BoundaryTypeOf(entity)?.ContainingNamespace is { IsGlobalNamespace: false } boundaryNamespace
            ? boundaryNamespace.ToDisplayString()
            : entity.ContainingNamespace is { IsGlobalNamespace: false } entityNamespace ? entityNamespace.ToDisplayString() : "";
        return new TenantOptionTableModel(ns, boundaryName, boundaryFullTypeName);
    }

    /// <summary>The member a <c>[TenantOptions]</c> marks, from the attribute's target.</summary>
    public static TenantOptionMemberModel? Transform(GeneratorAttributeSyntaxContext context, CancellationToken ct)
    {
        if (context.TargetSymbol is not IPropertySymbol { ContainingType: { } entity } property || SetOf(property) is not { } set)
            return null;

        return new TenantOptionMemberModel(entity.Name, property.Name, set, property.Type.SpecialType == SpecialType.System_String,
            TraitDetector.Detect(entity).IsMultiTenant, TableOf(entity), LocationInfo.From(property.Locations.FirstOrDefault()));
    }
}
