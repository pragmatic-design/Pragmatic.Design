using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

internal static partial class TraitPropertyResolver
{
    /// <summary>
    ///     The entity a foreign key of the entity's declared relations points to, or null when no key-owning relation declares a key of
    ///     that name.
    /// </summary>
    /// <remarks>
    ///     The reverse of <see cref="DeclaredForeignKeyTo(INamedTypeSymbol, INamedTypeSymbol)" />, for a feature that starts from the
    ///     member a write sets: the key is generated in a file no transform can see, so its target is read from the declaration, with the
    ///     naming rule <see cref="GetRelationForeignKeys" /> uses.
    /// </remarks>
    public static INamedTypeSymbol? TargetOfForeignKey(INamedTypeSymbol entitySymbol, string foreignKey)
    {
        foreach (var attr in entitySymbol.GetAttributes())
        {
            var (kind, target) = RelationAttributeReader.Read(attr.AttributeClass);
            if (!RelationAttributeReader.OwnsForeignKey(kind) || target is null)
                continue;

            var name = RelationForeignKeyNaming.Name(GetStringArgument(attr, "ForeignKey"), ReadNavigationName(attr), target.Name);
            if (string.Equals(name, foreignKey, StringComparison.Ordinal))
                return target;
        }

        return null;
    }
}
