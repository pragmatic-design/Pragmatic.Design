using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.DisplayNames.Transforms;

/// <summary>What <c>[HasDisplayName]</c> and <c>[ClassifiedBy]</c> say on an entity, read where its metadata is built.</summary>
internal static class DisplayNameAttributes
{
    /// <summary>Whether the entity declares <c>[HasDisplayName]</c>.</summary>
    public static bool Has(INamedTypeSymbol entity) => TraitPropertyResolver.HasDisplayName(entity);

    /// <summary>The type's own pattern, the attribute's argument; null without the attribute or without a pattern.</summary>
    public static string? Pattern(INamedTypeSymbol entity) => FirstArgument(entity, AttributeNames.HasDisplayName);

    /// <summary>The member <c>[ClassifiedBy]</c> names; null without the attribute.</summary>
    public static string? ClassifiedBy(INamedTypeSymbol entity) => FirstArgument(entity, AttributeNames.ClassifiedBy);

    /// <summary>Where the entity declares <paramref name="attribute" />, for a diagnostic; null when it does not.</summary>
    public static Location? Where(INamedTypeSymbol entity, string attribute)
        => Attribute(entity, attribute)?.ApplicationSyntaxReference?.GetSyntax().GetLocation();

    // No list pattern: the generator compiles for netstandard2.0, which has no System.Index.
    private static string? FirstArgument(INamedTypeSymbol entity, string attribute)
        => Attribute(entity, attribute) is { ConstructorArguments.Length: > 0 } data ? data.ConstructorArguments[0].Value as string : null;

    private static AttributeData? Attribute(INamedTypeSymbol entity, string name)
        => entity.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == name);
}
