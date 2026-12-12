using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The member a <c>[Lookup(Label = …)]</c> names as a row's label (#1134): what a DTO member marked <c>[OptionLabel]</c> over a foreign
///     key to the lookup reads.
/// </summary>
internal static class LookupLabelReader
{
    private const string LocalizedString = "Pragmatic.Internationalization.Types.LocalizedString";

    /// <summary>What a lookup declares: the name it gives, and whether that names a readable text property of the row.</summary>
    /// <param name="Named">What <c>Label</c> names; null when the lookup names none.</param>
    /// <param name="IsText">True when it names a readable <c>string</c> or <c>LocalizedString</c> property.</param>
    /// <param name="IsLocalized">True when that property is a <c>LocalizedString</c>.</param>
    public readonly record struct Declared(string? Named, bool IsText, bool IsLocalized);

    /// <summary>The label a lookup row offers, for a foreign key to it.</summary>
    /// <param name="Lookup">The lookup entity.</param>
    /// <param name="Member">Its label property.</param>
    /// <param name="IsLocalized">True when the label is a <c>LocalizedString</c>.</param>
    public sealed record Label(INamedTypeSymbol Lookup, string Member, bool IsLocalized);

    /// <summary>What the type's <c>[Lookup]</c> declares as its label; nothing named when it is not a lookup or names none.</summary>
    public static Declared Read(INamedTypeSymbol type)
    {
        var attribute = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == LookupActiveReader.LookupAttribute);
        if (attribute is null)
            return default;

        string? named = null;
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == "Label" && argument.Value.Value is string { Length: > 0 } value)
                named = value;
        }

        if (named is null)
            return default;
        var property = PropertyOf(type, named);
        var isString = property?.Type.SpecialType == SpecialType.System_String;
        var isLocalized = property?.Type.ToDisplayString().TrimEnd('?') == LocalizedString;
        return new Declared(named, isString || isLocalized, isLocalized);
    }

    /// <summary>
    ///     The label of the lookup row <paramref name="foreignKey" /> names: the lookup it points to, when that lookup names a valid label.
    ///     Null for a key to any other entity, and for a lookup that names none or one PRAG0653 reports.
    /// </summary>
    public static Label? For(INamedTypeSymbol entity, string foreignKey)
    {
        if (TraitPropertyResolver.TargetOfForeignKey(entity, foreignKey) is not { } lookup)
            return null;

        var declared = Read(lookup);
        return declared is { Named: { } member, IsText: true } ? new Label(lookup, member, declared.IsLocalized) : null;
    }

    private static IPropertySymbol? PropertyOf(INamedTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
            {
                if (member is IPropertySymbol { IsStatic: false, GetMethod: not null } property)
                    return property;
            }
        }

        return null;
    }
}
