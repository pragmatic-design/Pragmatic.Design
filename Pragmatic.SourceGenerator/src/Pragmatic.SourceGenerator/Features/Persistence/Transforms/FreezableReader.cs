using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     What <c>[Freezable]</c> says about an entity: whether it can be frozen, which of its members stay editable when it is, and which
///     freezable parents it is a part of.
/// </summary>
internal static class FreezableReader
{
    private const string PartOfAttributeName = "PartOfAttribute";
    private const string EntityAttributesNamespace = "Pragmatic.Persistence.Entity";

    /// <summary>Whether <paramref name="type" /> declares <c>[Freezable]</c>.</summary>
    public static bool IsFreezable(INamedTypeSymbol type)
        => type.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.Freezable);

    /// <summary>The members marked <c>[EditableWhenFrozen]</c>, the type's and its base types', by name.</summary>
    public static EquatableArray<string> EditableWhenFrozen(INamedTypeSymbol type)
    {
        var names = ImmutableArray.CreateBuilder<string>();
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            foreach (var member in current.GetMembers().OfType<IPropertySymbol>())
            {
                if (member.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == AttributeNames.EditableWhenFrozen) && !names.Contains(member.Name))
                    names.Add(member.Name);
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names.ToImmutable();
    }

    /// <summary>
    ///     The <c>[Freezable]</c> parents the entity is a <c>[PartOf]</c>, each with the key that points at it: a part is frozen with its
    ///     aggregate. A key to the parent's logic key (<c>ToLogicKey</c>) is not a <c>PersistenceId</c>, and is left out.
    /// </summary>
    public static EquatableArray<FrozenParentModel> FrozenParents(INamedTypeSymbol type)
    {
        var builder = ImmutableArray.CreateBuilder<FrozenParentModel>();
        ImmutableArray<ParentForeignKey>? keys = null;
        foreach (var attribute in type.GetAttributes())
        {
            if (attribute.AttributeClass is not { Name: PartOfAttributeName, TypeArguments.Length: 1 } declaration
                || declaration.ContainingNamespace?.ToDisplayString() != EntityAttributesNamespace
                || declaration.TypeArguments[0] is not INamedTypeSymbol parent
                || !IsFreezable(parent))
                continue;

            keys ??= TraitPropertyResolver.GetParentForeignKeys(type);
            foreach (var key in keys.Value)
            {
                if (key.PrincipalKey is null && SymbolEqualityComparer.Default.Equals(key.Parent, parent))
                    builder.Add(new FrozenParentModel($"global::{parent.ToDisplayString()}", key.Name));
            }
        }

        return builder.ToImmutable();
    }
}
