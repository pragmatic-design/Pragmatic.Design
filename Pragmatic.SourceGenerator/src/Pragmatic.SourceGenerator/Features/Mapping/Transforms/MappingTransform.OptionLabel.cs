using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Pragmatic.SourceGenerator.Features.Mapping.Analysis;
using Pragmatic.SourceGenerator.Features.Mapping.Models;
using Pragmatic.SourceGenerator.Features.Persistence.OptionSets;

namespace Pragmatic.SourceGenerator.Features.Mapping.Transforms;

internal static partial class MappingTransform
{
    private const string OptionLabelAttribute = "Pragmatic.Persistence.OptionSets.OptionLabelAttribute";

    /// <summary>
    ///     A property marked <c>[OptionLabel("Member")]</c>: the label of the option the source's member holds. Null when the property is not
    ///     marked; a mapping with no resolution when the member is not an option member of the source, which PRAG0303 then reports.
    /// </summary>
    /// <remarks>
    ///     Read after the row, as a <c>LocalizedString</c> read as a <c>string</c> is: the label is the option set's, written into the
    ///     generated <c>{Enum}Options</c> from the translation files, and its <c>.Value</c> is the request's culture with its fallback chain.
    /// </remarks>
    private static PropertyMappingModel? OptionLabelMapping(IPropertySymbol targetProp, ImmutableArray<IPropertySymbol> sourceProperties)
    {
        var attribute = targetProp.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == OptionLabelAttribute);
        if (attribute is null)
            return null;

        var memberName = attribute.ConstructorArguments.Length == 1 ? attribute.ConstructorArguments[0].Value as string : null;
        var member = sourceProperties.FirstOrDefault(p => string.Equals(p.Name, memberName, StringComparison.Ordinal));
        var set = member is null ? null : OptionSetNaming.ClassOf(member.Type);

        return new PropertyMappingModel
        {
            Location = PropertyLocation(targetProp),
            PropertyName = targetProp.Name,
            PropertyType = targetProp.Type.ToDisplayString(),
            IsNullable = targetProp.Type.NullableAnnotation == NullableAnnotation.Annotated,
            IsRequired = targetProp.IsRequired,
            IsInitOnly = PropertyAnalyzer.IsInitOnly(targetProp),
            Resolution = set is null ? MappingResolution.None : MappingResolution.Explicit,
            SourceExpression = set is null ? null : $"entity.{member!.Name}",
            SourcePropertyType = member?.Type.ToDisplayString(),
            SourceIsNullable = member?.Type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T },
            SourceIsEnum = set is not null,
            OptionLabelSet = set,
            IsSqlTranslatable = false,
        };
    }
}
