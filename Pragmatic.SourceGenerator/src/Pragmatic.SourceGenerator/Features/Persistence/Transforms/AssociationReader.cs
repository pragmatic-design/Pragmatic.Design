using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>What <c>[Associates&lt;TParent, TChild&gt;]</c> and <c>[AssociationRole]</c> say about an entity (#1140).</summary>
internal static class AssociationReader
{
    private const string AssociationsNamespace = "Pragmatic.Persistence.Associations";
    private const string AssociatesMetadataName = "AssociatesAttribute`2";
    private const string TemporalRelationInterface = "Pragmatic.Persistence.Entity.ITemporalRelation";

    /// <summary>The association <paramref name="type" /> declares; null when it declares no pair.</summary>
    public static AssociationModel? Read(INamedTypeSymbol type)
    {
        var pairs = ImmutableArray.CreateBuilder<AssociationPairModel>();
        foreach (var (attribute, parent, child) in Declarations(type))
        {
            pairs.Add(new AssociationPairModel(
                parent.Name, $"global::{parent.ToDisplayString()}",
                child.Name, $"global::{child.ToDisplayString()}",
                IntArgument(attribute, "OnParentDeleted"), IntArgument(attribute, "OnChildDeleted")));
        }

        if (pairs.Count == 0)
            return null;

        var role = RoleMembers(type).FirstOrDefault();
        var temporal = type.AllInterfaces.Any(i => i.ToDisplayString() == TemporalRelationInterface);
        return new AssociationModel(pairs.ToImmutable(), role?.Name, role?.Type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), temporal);
    }

    /// <summary>Whether <paramref name="type" /> declares a pair.</summary>
    public static bool IsAssociation(INamedTypeSymbol type) => Declarations(type).Any();

    /// <summary>Each <c>[Associates&lt;TParent, TChild&gt;]</c> on the type, with its two types.</summary>
    public static IEnumerable<(AttributeData Attribute, INamedTypeSymbol Parent, INamedTypeSymbol Child)> Declarations(INamedTypeSymbol type)
    {
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass is { IsGenericType: true, TypeArguments.Length: 2 } declaration
                && declaration.OriginalDefinition.MetadataName == AssociatesMetadataName
                && declaration.ContainingNamespace?.ToDisplayString() == AssociationsNamespace
                && declaration.TypeArguments[0] is INamedTypeSymbol parent
                && declaration.TypeArguments[1] is INamedTypeSymbol child)
                yield return (attribute, parent, child);
        }
    }

    /// <summary>The members marked <c>[AssociationRole]</c>, the type's own.</summary>
    public static IEnumerable<IPropertySymbol> RoleMembers(INamedTypeSymbol type)
        => type.GetMembers().OfType<IPropertySymbol>()
            .Where(p => p.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.AssociationRole));

    private static int IntArgument(AttributeData attribute, string name)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == name && argument.Value.Value is int value)
                return value;
        }

        return 0;
    }
}
