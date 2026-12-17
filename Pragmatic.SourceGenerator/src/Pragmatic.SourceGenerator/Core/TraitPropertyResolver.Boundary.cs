using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Core;

internal static partial class TraitPropertyResolver
{
    /// <summary>
    ///     The entities of <paramref name="assembly" /> that belong to the boundary <paramref name="boundaryFullTypeName" />, in the
    ///     order the assembly declares them.
    /// </summary>
    /// <remarks>
    ///     The same walk and the same cache the inverse relations use, and the same notion of belonging: <c>[BelongsTo]</c>,
    ///     <c>[Owns]</c>, or the single boundary of the assembly.
    /// </remarks>
    public static ImmutableArray<INamedTypeSymbol> EntitiesOfBoundary(IAssemblySymbol assembly, string boundaryFullTypeName)
    {
        var builder = ImmutableArray.CreateBuilder<INamedTypeSymbol>();
        foreach (var entity in EntitiesOf(assembly))
        {
            if (FindBoundary(entity) == boundaryFullTypeName)
                builder.Add(entity);
        }

        return builder.ToImmutable();
    }
}
