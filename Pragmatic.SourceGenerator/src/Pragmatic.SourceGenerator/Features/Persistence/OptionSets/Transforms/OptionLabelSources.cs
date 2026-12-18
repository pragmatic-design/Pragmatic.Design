using Microsoft.CodeAnalysis;
using Pragmatic.SourceGen;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Models;

namespace Pragmatic.SourceGenerator.Features.Persistence.OptionSets.Transforms;

/// <summary>
///     The one place that decides where the label of an entity's member comes from: a DTO's <c>[OptionLabel]</c>, a query's
///     <c>[Sort(ByLabel = true)]</c> and <c>[Filter(ByLabel = true)]</c>, on every engine, read it here.
/// </summary>
internal static class OptionLabelSources
{
    /// <summary>
    ///     The source of the label of <paramref name="member" /> of <paramref name="entity" />; null when the member holds no option: it is
    ///     not an <c>[OptionSet]</c> enum, not marked <c>[TenantOptions]</c>, and not a foreign key to a lookup that names its label.
    /// </summary>
    public static OptionLabelSource? Of(INamedTypeSymbol entity, string member)
    {
        var property = PropertyOf(entity, member);
        if (property is not null && OptionSetNaming.ClassOf(property.Type) is { } options)
        {
            var enumType = property.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable
                ? nullable.TypeArguments[0]
                : property.Type;
            var members = enumType.GetMembers().OfType<IFieldSymbol>().Where(f => f.HasConstantValue).Select(f => f.Name).ToEquatableArray();
            return new OptionLabelSource(member, options, enumType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat), members, null, null, null, null, false);
        }

        if (property is not null && TenantOptionReader.SetOf(property) is { } set)
            return new OptionLabelSource(member, null, null, [], TenantOptionReader.TableOf(entity).FullTypeName, set, "Key", "Label", true);

        // A foreign key to a [Lookup(Label = …)]: a [Relation] generates it, so it is read from the declaration, not from the members. A
        // lookup row is named by its persistence key, the column a [Relation]'s foreign key refers to.
        return LookupLabelReader.For(entity, member) is { } lookup
            ? new OptionLabelSource(member, null, null, [], lookup.Lookup.ToDisplayString(), null, "PersistenceId", lookup.Member, lookup.IsLocalized)
            : null;
    }

    /// <summary>
    ///     What a query's <c>[Sort(ByLabel = true)]</c> or <c>[Filter(ByLabel = true)]</c> reads of <paramref name="member" />: the label of the option
    ///     it holds (<see cref="Of" />), or the member's own text in the caller's language when it is a <c>LocalizedString</c>, the generated
    ///     <c>DisplayName</c> of a <c>[HasDisplayName]</c> entity included (#1136). Null when it is neither.
    /// </summary>
    /// <remarks>A DTO's <c>[OptionLabel]</c> reads <see cref="Of" /> only: a localized member is projected as itself, not as a label.</remarks>
    public static OptionLabelSource? ForQuery(INamedTypeSymbol entity, string member)
    {
        if (Of(entity, member) is { } option)
            return option;
        var localized = member == Core.TraitPropertyResolver.DisplayNameMember && Core.TraitPropertyResolver.HasDisplayName(entity)
                        || PropertyOf(entity, member) is { } property && Core.LocalizedStringType.Matches(property.Type.ToDisplayString());
        return localized ? new OptionLabelSource(member, null, null, [], null, null, null, null, true) : null;
    }

    /// <summary>The entity's property of that name, declared on it or inherited.</summary>
    public static IPropertySymbol? PropertyOf(INamedTypeSymbol type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetMembers(name).OfType<IPropertySymbol>().FirstOrDefault() is { } property)
                return property;
        }

        return null;
    }
}
