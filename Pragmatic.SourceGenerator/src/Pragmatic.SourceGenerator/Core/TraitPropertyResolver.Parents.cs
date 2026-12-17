using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

internal static partial class TraitPropertyResolver
{
    /// <summary>
    ///     The keys the entity holds to its parents in its own boundary: its many-to-one declarations, and the one-to-many declarations
    ///     of other entities that name it without a counterpart here.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Both sides, because either may describe the relationship alone: <c>[Relation.OneToMany&lt;Child&gt;]</c> on the parent puts
    ///         the key on the child as surely as <c>[Relation.ManyToOne&lt;Parent&gt;]</c> on the child does. The names follow
    ///         <c>RelationPairing.Resolve</c>: the child's own declaration wins, and from the parent's side the key is called after
    ///         <c>Inverse</c> or the parent's type.
    ///     </para>
    ///     <para>
    ///         A one-to-one is left out: which end holds the key is <c>IsPrincipal</c>'s to say, and its dependent is a part, not a child
    ///         that lives on its own. A relation across a boundary is left out too: the parent is in another store.
    ///     </para>
    /// </remarks>
    public static ImmutableArray<ParentForeignKey> GetParentForeignKeys(INamedTypeSymbol entitySymbol)
    {
        var ownBoundary = FindBoundary(entitySymbol);
        var builder = ImmutableArray.CreateBuilder<ParentForeignKey>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var attr in entitySymbol.GetAttributes())
        {
            var (kind, parent) = RelationAttributeReader.Read(attr.AttributeClass);
            if (kind != "ManyToOne" || parent is null)
                continue;
            if (IsCrossBoundary(ownBoundary, FindBoundary(parent)))
                continue;

            var principalKey = PrincipalKeyOf(attr, kind, parent);
            var name = RelationForeignKeyNaming.Name(GetStringArgument(attr, "ForeignKey"), ReadNavigationName(attr), parent.Name, principalKey?.Name);
            if (seen.Add(name))
                builder.Add(new ParentForeignKey(name, !(GetBoolArgument(attr, "Required") ?? true), parent, principalKey?.Name));
        }

        foreach (var parent in EntitiesOf(entitySymbol.ContainingAssembly))
        {
            if (IsCrossBoundary(ownBoundary, FindBoundary(parent)))
                continue;

            foreach (var attr in parent.GetAttributes())
            {
                var (kind, child) = RelationAttributeReader.Read(attr.AttributeClass);
                if (kind != "OneToMany" || child is null || !SymbolEqualityComparer.Default.Equals(child, entitySymbol))
                    continue;

                // A child that declares its own end has been read above, under the name it gives the key.
                if (DeclaresManyToOneTo(entitySymbol, parent))
                    continue;

                var name = RelationForeignKeyNaming.Name(null, GetStringArgument(attr, "Inverse") ?? parent.Name, parent.Name);
                if (seen.Add(name))
                    builder.Add(new ParentForeignKey(name, false, parent, null));
            }
        }

        return builder.ToImmutable();
    }

    private static bool DeclaresManyToOneTo(INamedTypeSymbol entitySymbol, INamedTypeSymbol parent)
    {
        foreach (var attr in entitySymbol.GetAttributes())
        {
            var (kind, target) = RelationAttributeReader.Read(attr.AttributeClass);
            if (kind == "ManyToOne" && SymbolEqualityComparer.Default.Equals(target, parent))
                return true;
        }

        return false;
    }
}
