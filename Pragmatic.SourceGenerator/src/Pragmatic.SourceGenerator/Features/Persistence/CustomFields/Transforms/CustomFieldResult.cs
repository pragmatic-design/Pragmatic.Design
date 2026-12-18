using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Core;

namespace Pragmatic.SourceGenerator.Features.Persistence.CustomFields.Transforms;

/// <summary>Whether a read's result carries the custom field values of a <c>[HasCustomFields]</c> entity, and whether the read can filter them.</summary>
internal static class CustomFieldResult
{
    private const string ValuesType = "Pragmatic.Persistence.CustomFields.CustomFieldValues";

    /// <summary>
    ///     <c>Filters</c>: <paramref name="result" /> is a type other than the entity, with a <c>CustomFields</c> member of the values' type and a
    ///     public setter, so the read sets the caller's part on it. <c>NotSettable</c>: the member is there and cannot be set after construction.
    /// </summary>
    /// <remarks>
    ///     The entity itself is not filtered: it is the row, and a read that answers it hands over what a save would write back. A DTO is what a
    ///     caller is shown.
    /// </remarks>
    public static (bool Filters, bool NotSettable) Read(ITypeSymbol entity, ITypeSymbol result)
    {
        if (entity is not INamedTypeSymbol named || !TraitPropertyResolver.HasCustomFields(named)
            || SymbolEqualityComparer.Default.Equals(entity, result))
            return (false, false);

        for (var type = result; type is not null; type = type.BaseType)
        {
            foreach (var member in type.GetMembers(TraitPropertyResolver.CustomFieldsMember))
            {
                if (member is not IPropertySymbol { IsStatic: false } property
                    || property.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString() != ValuesType)
                    continue;

                var settable = property.SetMethod is { DeclaredAccessibility: Accessibility.Public, IsInitOnly: false };
                return (settable, !settable);
            }
        }

        return (false, false);
    }
}
