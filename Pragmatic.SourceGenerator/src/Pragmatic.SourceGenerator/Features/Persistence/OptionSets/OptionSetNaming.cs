using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

/// <summary>
///     The one place that names the class the generator writes for an enum marked <c>[OptionSet]</c>: the template that writes it and every
///     feature that calls it (the mapping of a label) read the name here, so the two cannot drift.
/// </summary>
internal static class OptionSetNaming
{
    /// <summary>The class written for <paramref name="enumName" />: <c>{Enum}Options</c>.</summary>
    public static string ClassName(string enumName) => NamingHelper.AppendSuffix(enumName, "Options");

    /// <summary>
    ///     The class written for <paramref name="type" />, fully qualified with <c>global::</c>, when it is an enum marked <c>[OptionSet]</c>
    ///     (nullable or not); null otherwise.
    /// </summary>
    public static string? ClassOf(ITypeSymbol type)
    {
        var unwrapped = type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
            ? nullable.TypeArguments[0]
            : type;
        if (unwrapped is not INamedTypeSymbol { TypeKind: TypeKind.Enum } enumType
            || !enumType.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == OptionSetTransform.OptionSetAttribute))
            return null;

        var ns = enumType.ContainingNamespace is { IsGlobalNamespace: false } containing ? containing.ToDisplayString() + "." : "";
        return "global::" + ns + ClassName(enumType.Name);
    }
}
