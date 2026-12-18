using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

internal static partial class TraitPropertyResolver
{
    /// <summary>
    ///     The direct relations a <c>[HasDisplayName]</c> pattern may read through: each many-to-one the entity declares (its parent's columns) and
    ///     each one-to-many it declares (its children's count), named as the navigations the relation generator writes.
    /// </summary>
    /// <remarks>
    ///     A relation across a boundary is left out, as <see cref="GetParentForeignKeys" /> leaves it out: the other side may live in another
    ///     database, where one statement cannot read it. A child's key back to the record is named as <see cref="GetParentForeignKeys" /> names
    ///     it on the child, the one rule the relation generator writes the column from.
    /// </remarks>
    public static ImmutableArray<DisplayNameRelation> GetDisplayNameRelations(INamedTypeSymbol entitySymbol)
    {
        var ownBoundary = FindBoundary(entitySymbol);
        var builder = ImmutableArray.CreateBuilder<DisplayNameRelation>();
        foreach (var attr in entitySymbol.GetAttributes())
        {
            var (kind, target) = RelationAttributeReader.Read(attr.AttributeClass);
            if (target is null || IsCrossBoundary(ownBoundary, FindBoundary(target)))
                continue;

            var navigation = ReadNavigationName(attr);
            if (kind == "ManyToOne")
            {
                var principalKey = PrincipalKeyOf(attr, kind, target);
                var foreignKey = RelationForeignKeyNaming.Name(GetStringArgument(attr, "ForeignKey"), navigation, target.Name, principalKey?.Name);
                builder.Add(new DisplayNameRelation(RelationNavigationNaming.Reference(navigation, target.Name), false, target, foreignKey, principalKey?.Name));
            }
            else if (kind == "OneToMany")
            {
                foreach (var key in GetParentForeignKeys(target))
                {
                    if (!SymbolEqualityComparer.Default.Equals(key.Parent, entitySymbol))
                        continue;
                    builder.Add(new DisplayNameRelation(RelationNavigationNaming.Collection(navigation, target.Name), true, target, key.Name, null));
                    break;
                }
            }
        }

        return builder.ToImmutable();
    }
}
