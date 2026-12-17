using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Actions.Models;

namespace Pragmatic.SourceGenerator.Features.Actions.Transforms;

internal static partial class MutationTransform
{
    /// <summary>
    ///     The entity a hand-written <c>[Mutation]</c> restores, or null when the type is not a restore mutation.
    /// </summary>
    /// <remarks>
    ///     The same reading of the base type and the mode as <see cref="Transform" />, for a caller that holds the symbol and not the
    ///     attribute context: the recycle bin, which dispatches to the restore a boundary already has.
    /// </remarks>
    internal static INamedTypeSymbol? RestoredEntityOf(INamedTypeSymbol symbol)
    {
        var mutationAttributes = symbol.GetAttributes()
            .Where(a => a.AttributeClass?.ToDisplayString() == AttributeNames.Mutation)
            .ToImmutableArray();
        if (mutationAttributes.IsEmpty)
            return null;

        var (isMutation, entityType) = AnalyzeMutationBase(symbol);
        if (!isMutation || entityType is null)
            return null;

        return DetectMode(mutationAttributes, symbol.Name, entityType.Name) == MutationModeValue.Restore ? entityType : null;
    }
}
