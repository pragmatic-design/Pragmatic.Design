using System.Linq;
using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Features.Persistence.Transforms;

/// <summary>
///     The specification that selects an entity's row by its domain key, as an engine's repository calls it: the <c>By{Key}</c> the entity's
///     shape declares (<c>SpecificationTemplate</c>), its arguments read from an instance of the entity.
/// </summary>
/// <remarks>
///     The Sql and documents engines compile the specifications in the shape, so a read through this one is a compiled read with the caller's
///     filters, as <c>GetBy{Key}Async</c> is. Writing the predicate here a second time would be a copy that the engines do not compile.
/// </remarks>
internal static class LogicKeyRead
{
    /// <summary>The call on <paramref name="instance" />'s values; null when <paramref name="entity" /> declares no <c>[LogicKey]</c>.</summary>
    public static string? Of(INamedTypeSymbol entity, string instance)
    {
        var keys = EntityTransform.CollectLogicKeys(entity).AsImmutableArray();
        if (keys.Length == 0)
            return null;

        var container = entity.ContainingNamespace.IsGlobalNamespace
            ? $"global::{entity.Name}Specifications"
            : $"global::{entity.ContainingNamespace.ToDisplayString()}.{entity.Name}Specifications";
        var method = $"By{string.Join("And", keys.Select(k => k.Name))}";
        var arguments = string.Join(", ", keys.Select(k => $"{instance}.{k.Name}"));
        return $"{container}.{method}({arguments})";
    }
}
