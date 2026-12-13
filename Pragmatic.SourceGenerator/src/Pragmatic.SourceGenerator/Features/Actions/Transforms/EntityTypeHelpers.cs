using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Features.Actions.Transforms;

internal static class EntityTypeHelpers
{
    private const string EntityAttributes = "Pragmatic.Persistence.Entity";

    /// <summary>
    ///     The type of the entity's identifier, or null when the type is not an entity.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         An entity is a type that implements <c>IEntity</c>: the generator does not add the interface, so the
    ///         author's declaration carries it, here and in a referenced assembly alike. A type marked
    ///         <c>[Entity]</c> without it is PRAG0605, and left out of generation everywhere: answering "entity" for
    ///         it here would have the operations, endpoints and traits that name it generate against members the
    ///         persistence code no longer writes.
    ///     </para>
    ///     <para>
    ///         ⚠️ It reads no identifier: every entity is keyed by a <c>Guid</c>. A null answer is "not an entity",
    ///         not "unknown key type", and for a real entity it would generate <c>LoadEntityAsync</c> as
    ///         <c>Task.FromResult&lt;TEntity?&gt;(null)</c>, matching nothing, with <c>PRAG0435</c> standing down.
    ///         That cannot reach a build now: the only entity it answers null for is one PRAG0605 already fails.
    ///     </para>
    /// </remarks>
    public static ITypeSymbol? GetEntityKeyType(ITypeSymbol entityType, Compilation compilation)
        => DeclaresEntityInterface(entityType)
            ? compilation.GetTypeByMetadataName("System.Guid")
            : null;

    /// <summary>
    ///     Whether the type implements <c>IEntity</c>, or names it in its base list without it resolving.
    /// </summary>
    /// <remarks>
    ///     An unresolved name first in a base list is taken for the base class, an error type, so it is not among the
    ///     interfaces. The compiler already reports it (a missing <c>using</c> is a CS0246 on that line), and PRAG0605
    ///     would ask the author for the very thing they wrote.
    /// </remarks>
    public static bool DeclaresEntityInterface(ITypeSymbol type)
        => type.AllInterfaces.Any(i => i.Name == "IEntity")
           || type.BaseType is { TypeKind: TypeKind.Error, Name: "IEntity" };

    /// <summary>
    ///     Whether the type — or a base of it — is marked <c>[Entity]</c>, whether or not it implements
    ///     <c>IEntity</c>.
    /// </summary>
    /// <remarks>
    ///     For a check that must stand down where PRAG0605 already speaks: a trait on a class marked <c>[Entity]</c>
    ///     without the interface is that class's one error, not a second one saying it is no entity.
    /// </remarks>
    public static bool IsMarkedEntity(ITypeSymbol entityType)
    {
        for (var current = entityType as INamedTypeSymbol; current is not null; current = current.BaseType)
        {
            foreach (var attribute in current.GetAttributes())
            {
                if (attribute.AttributeClass is { Name: "EntityAttribute" } declaration
                    && declaration.ContainingNamespace?.ToDisplayString() == EntityAttributes)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
