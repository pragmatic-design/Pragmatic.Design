using Microsoft.CodeAnalysis;

namespace Pragmatic.SourceGenerator.Features.Manifest.Transforms;

/// <summary>
///     A named type that is a dictionary on the wire: a class or struct of its own implementing
///     <c>IReadOnlyDictionary&lt;K, V&gt;</c> or <c>IDictionary&lt;K, V&gt;</c>, such as <c>CustomFieldValues</c>.
/// </summary>
/// <remarks>
///     System.Text.Json writes such a type as a JSON object keyed by its keys, not as its properties. Described as a DTO, the manifest
///     would publish its <c>Keys</c>, <c>Values</c> and <c>Count</c>, a shape no response carries, and a client generated from it would
///     read every value as a default. It is published as its dictionary interface instead, the way a <c>Dictionary&lt;K, V&gt;</c>
///     property already is.
/// </remarks>
internal static class WireDictionary
{
    /// <summary>The dictionary interface <paramref name="type" /> is written as, or null when it is not a dictionary type of its own.</summary>
    public static INamedTypeSymbol? Of(ITypeSymbol type)
    {
        // A constructed generic (Dictionary<K, V> itself) already names its key and value types: nothing to replace.
        if (type is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct, IsGenericType: false } named)
            return null;

        return named.AllInterfaces.FirstOrDefault(static i => i is { TypeArguments.Length: 2, Name: "IReadOnlyDictionary" or "IDictionary" }
                                                               && i.ContainingNamespace.ToDisplayString() == "System.Collections.Generic");
    }
}
