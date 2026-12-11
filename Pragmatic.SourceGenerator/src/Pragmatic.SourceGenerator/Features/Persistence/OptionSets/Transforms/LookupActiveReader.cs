using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The member a <c>[Lookup(Active = …)]</c> names to say whether a row may still be chosen: a lookup table is an option set whose
///     rows come from the database, and an inactive row is an inactive option (#1134).
/// </summary>
internal static class LookupActiveReader
{
    public const string LookupAttribute = "Pragmatic.Persistence.Entity.LookupAttribute";

    /// <summary>What a lookup declares: the name it gives, and whether that names a readable <c>bool</c> property of the row.</summary>
    public readonly record struct Declared(string? Named, bool IsBool);

    /// <summary>What the type's <c>[Lookup]</c> declares as its Active member; nothing named when it is not a lookup or names none.</summary>
    public static Declared Read(INamedTypeSymbol type)
    {
        var attribute = type.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == LookupAttribute);
        if (attribute is null)
            return default;

        string? named = null;
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Key == "Active" && argument.Value.Value is string { Length: > 0 } value)
                named = value;
        }

        return named is null ? default : new Declared(named, IsBoolProperty(type, named));
    }

    /// <summary>
    ///     The check a write of <paramref name="foreignKey" /> needs: the lookup it points to, when that lookup names a valid Active member.
    ///     Null for a key to any other entity, and for a lookup that names none or one PRAG0647 reports.
    /// </summary>
    public static LookupActiveCheck? CheckFor(INamedTypeSymbol entity, string foreignKey)
    {
        if (TraitPropertyResolver.TargetOfForeignKey(entity, foreignKey) is not { } lookup)
            return null;

        var declared = Read(lookup);
        return declared is { Named: { } member, IsBool: true }
            ? new LookupActiveCheck(lookup.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), member)
            : null;
    }

    private static bool IsBoolProperty(INamedTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
            {
                if (member is IPropertySymbol { IsStatic: false, GetMethod: not null, Type.SpecialType: SpecialType.System_Boolean })
                    return true;
            }
        }

        return false;
    }
}
